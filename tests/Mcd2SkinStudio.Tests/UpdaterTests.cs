using Mcd2SkinStudio.Core.Updates;

namespace Mcd2SkinStudio.Tests;

public class UpdaterTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("mcd2update").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    static string Release(string tag, bool exe = true, bool hash = true, bool prerelease = false)
    {
        var assets = new List<string>();
        if (exe) assets.Add("""{"name":"MCD2SkinStudio.exe","browser_download_url":"https://example.test/MCD2SkinStudio.exe"}""");
        if (hash) assets.Add("""{"name":"MCD2SkinStudio.exe.sha256","browser_download_url":"https://example.test/MCD2SkinStudio.exe.sha256"}""");
        return $$"""{"tag_name":"{{tag}}","html_url":"https://example.test/releases/{{tag}}","draft":false,"prerelease":{{(prerelease ? "true" : "false")}},"assets":[{{string.Join(",", assets)}}]}""";
    }

    [Fact]
    public void Newer_release_with_exe_and_hash_is_offered()
    {
        var u = Updater.Parse(Release("v0.4.0"), "0.3.1");
        Assert.NotNull(u);
        Assert.Equal(new Version(0, 4, 0), u.Version);
        Assert.Equal("https://example.test/MCD2SkinStudio.exe", u.ExeUrl);
        Assert.Equal("https://example.test/MCD2SkinStudio.exe.sha256", u.HashUrl);
        Assert.Equal("https://example.test/releases/v0.4.0", u.PageUrl);
    }

    [Theory]
    [InlineData("v0.3.1", "0.3.1")]     // same
    [InlineData("v0.3.0", "0.3.1")]     // older
    [InlineData("v0.3", "0.3.0")]       // 0.3 == 0.3.0
    [InlineData("nightly", "0.3.1")]    // not a version
    public void Same_older_or_odd_releases_are_ignored(string tag, string current) =>
        Assert.Null(Updater.Parse(Release(tag), current));

    [Fact]
    public void Releases_without_the_exe_or_its_hash_or_marked_prerelease_are_ignored()
    {
        Assert.Null(Updater.Parse(Release("v1.0.0", exe: false), "0.3.1"));
        Assert.Null(Updater.Parse(Release("v1.0.0", hash: false), "0.3.1"));
        Assert.Null(Updater.Parse(Release("v1.0.0", prerelease: true), "0.3.1"));
    }

    [Fact]
    public void Versions_compare_numerically()
    {
        Assert.True(Updater.TryVersion("v0.10.0", out var ten));
        Assert.True(Updater.TryVersion("0.9.9", out var nine));
        Assert.True(ten > nine);
        Assert.True(Updater.TryVersion("V1.2.3-beta", out var beta));
        Assert.Equal(new Version(1, 2, 3), beta);
    }

    [Fact]
    public void Hash_file_is_read_like_the_release_workflow_writes_it()
    {
        var hex = new string('a', 63) + "F";
        Assert.Equal(hex.ToLowerInvariant(), Updater.ParseHashFile($"{hex}  MCD2SkinStudio.exe\r\n"));
        Assert.Null(Updater.ParseHashFile("not a hash"));
        Assert.Null(Updater.ParseHashFile(""));
    }

    [Fact]
    public async Task Swap_puts_the_new_exe_in_place_and_keeps_the_old_one_aside()
    {
        string exe = Path.Combine(_dir, "MCD2SkinStudio.exe"), fresh = exe + ".new";
        File.WriteAllText(exe, "old");
        File.WriteAllText(fresh, "new");
        Updater.Swap(exe, fresh);
        Assert.Equal("new", File.ReadAllText(exe));
        Assert.Equal("old", File.ReadAllText(Updater.OldPath(exe)));
        Assert.False(File.Exists(fresh));
        await Updater.CleanUpAsync(exe);
        Assert.False(File.Exists(Updater.OldPath(exe)));
    }

    [Fact]
    public void Failed_swap_puts_the_current_exe_back()
    {
        string exe = Path.Combine(_dir, "MCD2SkinStudio.exe");
        File.WriteAllText(exe, "old");
        Assert.ThrowsAny<IOException>(() => Updater.Swap(exe, exe + ".missing"));
        Assert.Equal("old", File.ReadAllText(exe));
        Assert.False(File.Exists(Updater.OldPath(exe)));
    }
}
