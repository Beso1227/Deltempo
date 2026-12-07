using System;
using System.IO;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Bounds for the hand-rolled Shell Link parser: oversized files, out-of-block
/// offsets, and over-long target strings must fail closed (empty result) instead
/// of allocating in proportion to attacker-controlled file size.
/// </summary>
public class ShortcutParserBoundsTests : IDisposable
{
    private readonly string _dir;

    public ShortcutParserBoundsTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "Deltempo_Lnk_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static byte[] MakeShortcut(uint localBasePathOffset, string target, int totalSize = 0)
    {
        byte[] targetBytes = System.Text.Encoding.ASCII.GetBytes(target + "\0");
        int linkInfoSize = 0x1C + targetBytes.Length;
        int size = totalSize > 0 ? totalSize : 0x4C + linkInfoSize;
        byte[] bytes = new byte[size];

        BitConverter.GetBytes((uint)0x4C).CopyTo(bytes, 0); // header size
        // flags at offset 20 stay 0 (no IDList).
        BitConverter.GetBytes((uint)linkInfoSize).CopyTo(bytes, 0x4C);
        BitConverter.GetBytes((uint)0x1C).CopyTo(bytes, 0x4C + 4); // LinkInfoHeaderSize
        BitConverter.GetBytes(localBasePathOffset).CopyTo(bytes, 0x4C + 16); // LocalBasePathOffset

        int targetPos = 0x4C + (int)localBasePathOffset;
        if (targetPos >= 0 && targetPos < bytes.Length)
        {
            Array.Copy(targetBytes, 0, bytes, targetPos, Math.Min(targetBytes.Length, bytes.Length - targetPos));
        }
        return bytes;
    }

    [Fact]
    public void ResolveShortcutTarget_ValidShortcut_ReturnsTarget()
    {
        string path = Path.Combine(_dir, "valid.lnk");
        File.WriteAllBytes(path, MakeShortcut(0x1C, @"C:\Apps\helper.exe"));

        Assert.Equal(@"C:\Apps\helper.exe", StartupManagerService.ResolveShortcutTarget(path));
    }

    [Fact]
    public void ResolveShortcutTarget_OversizedFile_ReturnsEmpty()
    {
        string path = Path.Combine(_dir, "huge.lnk");
        File.WriteAllBytes(path, MakeShortcut(0x1C, @"C:\Apps\helper.exe", totalSize: (1024 * 1024) + 1));

        Assert.Equal(string.Empty, StartupManagerService.ResolveShortcutTarget(path));
    }

    [Fact]
    public void ResolveShortcutTarget_OffsetBeyondLinkInfo_ReturnsEmpty()
    {
        string path = Path.Combine(_dir, "badoffset.lnk");
        // Offset points far beyond the LinkInfo block/file content.
        File.WriteAllBytes(path, MakeShortcut(0x7FF0, @"C:\Apps\helper.exe"));

        Assert.Equal(string.Empty, StartupManagerService.ResolveShortcutTarget(path));
    }

    [Fact]
    public void ResolveShortcutTarget_OverlongTarget_ReturnsEmpty()
    {
        string path = Path.Combine(_dir, "long.lnk");
        string longTarget = @"C:\Apps\" + new string('a', 5000) + ".exe";
        File.WriteAllBytes(path, MakeShortcut(0x1C, longTarget));

        Assert.Equal(string.Empty, StartupManagerService.ResolveShortcutTarget(path));
    }
}
