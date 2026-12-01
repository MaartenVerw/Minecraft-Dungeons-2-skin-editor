using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Mcd2SkinStudio.Core.Game;
using Mcd2SkinStudio.Core.IoStore;

namespace Mcd2SkinStudio.Cli;

/// <summary>
/// Maintainer tool (CLI only, never in the app): finds the archive key in the memory of the user's own
/// running game. Read-only: OpenProcess(QUERY_INFORMATION | VM_READ) and ReadProcessMemory.
/// UE keeps registered pak keys as (FGuid, FAESKey) pairs; the main key has an all-zero GUID, so every
/// 32 bytes after 16 zero bytes is a candidate. A candidate is right when it decrypts the start of the
/// .utoc directory index to the mount point "../../../". Port of tools/find_aes_key.py.
/// </summary>
static class KeyFinder
{
    public static byte[]? Find(GameInstall g, TextWriter log)
    {
        var utoc = IoStoreReader.ReadShared(g.UtocPath);
        var proc = Process.GetProcesses().FirstOrDefault(p => p.ProcessName.StartsWith("Dungeons-Win", StringComparison.OrdinalIgnoreCase)
                                                              && p.ProcessName.EndsWith("-Shipping", StringComparison.OrdinalIgnoreCase))
                   ?? throw new Core.StudioException("Start the game first (Dungeons-Win*-Shipping.exe is not running). The main menu is enough.");
        var h = OpenProcess(0x0400 | 0x0010, false, proc.Id);
        if (h == IntPtr.Zero) throw new Core.StudioException($"Windows refused read access to the game ({new Win32Exception(Marshal.GetLastWin32Error()).Message}).");
        var sw = Stopwatch.StartNew();
        var tested = new HashSet<string>();
        try
        {
            const int Chunk = 64 << 20;
            var buf = new byte[Chunk];
            long addr = 0;
            while (VirtualQueryEx(h, (IntPtr)addr, out var m, Marshal.SizeOf<MBI>()) != 0)
            {
                long @base = (long)m.BaseAddress, size = (long)m.RegionSize;
                addr = @base + size;
                if (m.State != 0x1000 || m.Protect == 0 || (m.Protect & 0x101) != 0 || m.Type == 0x1000000) continue;   // committed, readable, not guard/noaccess, not image
                for (long off = 0; off < size; off += Chunk - 48)
                {
                    int want = (int)Math.Min(Chunk, size - off);
                    if (!ReadProcessMemory(h, (IntPtr)(@base + off), buf, want, out var got) || got == 0) continue;
                    var key = Scan(buf.AsSpan(0, (int)got), utoc, tested);
                    if (key != null)
                    {
                        log.WriteLine($"({tested.Count} candidates, {sw.Elapsed.TotalSeconds:0}s)");
                        return key;
                    }
                }
            }
        }
        finally { CloseHandle(h); }
        log.WriteLine($"No valid key found ({tested.Count} candidates, {sw.Elapsed.TotalSeconds:0}s). The key storage may have changed.");
        return null;
    }

    static byte[]? Scan(ReadOnlySpan<byte> d, byte[] utoc, HashSet<string> tested)
    {
        int zeros = 0;
        for (int i = 0; i + 32 <= d.Length; i++)
        {
            if (d[i] == 0) { zeros++; continue; }
            if (zeros >= 16)
            {
                var k = d.Slice(i, 32);
                if (Distinct(k) >= 20)
                {
                    var arr = k.ToArray();
                    if (tested.Add(Convert.ToHexString(arr)) && IoStoreReader.KeyOpensIndex(utoc, arr)) return arr;
                }
            }
            zeros = 0;
        }
        return null;
    }

    static int Distinct(ReadOnlySpan<byte> k)
    {
        Span<bool> seen = stackalloc bool[256];
        int n = 0;
        foreach (var b in k) if (!seen[b]) { seen[b] = true; n++; }
        return n;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MBI
    {
        public IntPtr BaseAddress, AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public UIntPtr RegionSize;
        public uint State, Protect, Type;
    }

    [DllImport("kernel32", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", SetLastError = true)] static extern nint VirtualQueryEx(IntPtr h, IntPtr addr, out MBI info, int len);
    [DllImport("kernel32", SetLastError = true)] static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out nint read);
}
