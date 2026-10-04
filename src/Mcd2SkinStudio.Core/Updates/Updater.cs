using System.Security.Cryptography;
using System.Text.Json;

namespace Mcd2SkinStudio.Core.Updates;

/// <param name="Version">The newer version, e.g. 0.4.0.</param>
/// <param name="PageUrl">The release page ("what's new").</param>
public sealed record UpdateInfo(Version Version, string ExeUrl, string HashUrl, string PageUrl);

/// <summary>
/// Finds a newer release on GitHub and swaps the running exe for it. The user's skins and settings
/// live in %APPDATA%\MCD2SkinStudio, not next to the exe, so an update never touches them.
/// </summary>
public static class Updater
{
    public const string LatestReleaseApi = "https://api.github.com/repos/MaartenVerw/Minecraft-Dungeons-2-skin-editor/releases/latest";
    public const string ExeAsset = "MCD2SkinStudio.exe";
    public const string HashAsset = ExeAsset + ".sha256";
    static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(5);
    static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(10);

    /// <summary>The newer release, or null when this is the latest or GitHub can't be reached.</summary>
    public static async Task<UpdateInfo?> CheckAsync(string currentVersion, CancellationToken ct = default)
    {
        try
        {
            using var http = Client(CheckTimeout);
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            var json = await http.GetStringAsync(LatestReleaseApi, ct).ConfigureAwait(false);
            var u = Parse(json, currentVersion);
            if (u != null) Log.Info($"Update available: {u.Version}");
            return u;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            Log.Info("Update check failed: " + e.Message);
            return null;
        }
    }

    /// <summary>Reads a GitHub "latest release" response. Null unless it is newer and has the exe and its hash.</summary>
    public static UpdateInfo? Parse(string json, string currentVersion)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) return null;
        if (r.TryGetProperty("prerelease", out var p) && p.ValueKind == JsonValueKind.True) return null;
        if (!TryVersion(r.TryGetProperty("tag_name", out var tag) ? tag.GetString() : null, out var latest)
            || !TryVersion(currentVersion, out var current) || latest <= current)
            return null;
        string? exe = null, hash = null;
        if (r.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.TryGetProperty("name", out var n) ? n.GetString() : null;
                var url = a.TryGetProperty("browser_download_url", out var b) ? b.GetString() : null;
                if (url == null) continue;
                if (string.Equals(name, ExeAsset, StringComparison.OrdinalIgnoreCase)) exe = url;
                else if (string.Equals(name, HashAsset, StringComparison.OrdinalIgnoreCase)) hash = url;
            }
        if (exe == null || hash == null) return null;
        var page = r.TryGetProperty("html_url", out var h) ? h.GetString() : null;
        return new UpdateInfo(latest, exe, hash, page ?? "https://github.com/MaartenVerw/Minecraft-Dungeons-2-skin-editor/releases/latest");
    }

    /// <summary>"v0.4.0" or "0.4.0" → 0.4.0 (three parts, so 0.4 == 0.4.0).</summary>
    public static bool TryVersion(string? s, out Version v)
    {
        v = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim().TrimStart('v', 'V');
        int dash = s.IndexOfAny(['-', '+']);
        if (dash >= 0) s = s[..dash];
        if (!Version.TryParse(s, out var parsed)) return false;
        v = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build));
        return true;
    }

    /// <summary>Downloads the new exe to <paramref name="target"/> and checks it against the release's
    /// SHA-256. Deletes the file and throws <see cref="StudioException"/> when it doesn't match.</summary>
    public static async Task DownloadAsync(UpdateInfo u, string target, IProgress<int>? percent = null, CancellationToken ct = default)
    {
        using var http = Client(DownloadTimeout);
        string expected;
        try
        {
            expected = ParseHashFile(await http.GetStringAsync(u.HashUrl, ct).ConfigureAwait(false))
                ?? throw new StudioException("The update's checksum file is unreadable. Try again later, or download the new version from GitHub.");
            using var resp = await http.GetAsync(u.ExeUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            long? total = resp.Content.Headers.ContentLength;
            await using (var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var dst = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buf = new byte[81920];
                long done = 0;
                int last = -1, n;
                while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                    done += n;
                    int pc = total > 0 ? (int)(done * 100 / total.Value) : -1;
                    if (pc != last) percent?.Report(last = pc);
                }
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            TryDelete(target);
            throw new StudioException("The update couldn't be downloaded. Check your internet connection and try again.");
        }
        string actual;
        await using (var f = File.OpenRead(target))
            actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(f, ct).ConfigureAwait(false));
        if (actual != expected)
        {
            TryDelete(target);
            Log.Error($"Update hash mismatch: expected {expected}, got {actual}");
            throw new StudioException("The downloaded update was damaged, so it wasn't used. Try again later.");
        }
    }

    /// <summary>"&lt;hex&gt;  MCD2SkinStudio.exe" → the lower-case hex, or null.</summary>
    public static string? ParseHashFile(string text)
    {
        var first = text.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant();
        return first is { Length: 64 } && first.All(Uri.IsHexDigit) ? first : null;
    }

    /// <summary>
    /// Puts <paramref name="newExe"/> where <paramref name="currentExe"/> is. Windows lets a running exe be
    /// renamed (not deleted), so the old one becomes "&lt;name&gt;.old" and is deleted on the next start.
    /// On failure everything is put back as it was.
    /// </summary>
    public static void Swap(string currentExe, string newExe)
    {
        var old = OldPath(currentExe);
        TryDelete(old);
        File.Move(currentExe, old);
        try
        {
            File.Move(newExe, currentExe);
        }
        catch
        {
            File.Move(old, currentExe);
            throw;
        }
    }

    public static string OldPath(string exe) => exe + ".old";

    /// <summary>Deletes the previous version left behind by <see cref="Swap"/>. It may still be closing,
    /// so this retries for a few seconds; whatever is left is retried on the next start.</summary>
    public static async Task CleanUpAsync(string exe)
    {
        var old = OldPath(exe);
        for (int i = 0; i < 20 && File.Exists(old); i++)
        {
            if (TryDelete(old)) { Log.Info("Removed the previous version " + old); return; }
            await Task.Delay(500).ConfigureAwait(false);
        }
    }

    static bool TryDelete(string path)
    {
        try { File.Delete(path); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static HttpClient Client(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MCD2SkinStudio");
        return http;
    }
}
