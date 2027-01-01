using System.Diagnostics;
using System.IO;
using System.Text;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins LargeFileHunterService.MoveToRecycleBin against a REAL file. The helper
/// previously passed `expectedSize: -1` into revalidation, which bound to the
/// non-nullable overload and failed the size-drift check for every file — so file
/// recycling through this helper (Offload default, folder scans, CLI duplicates) returned
/// false forever. Unit tests missed it because they always injected a fake recycle
/// action. Also pins: unverified SHFileOperation results are not reported as success,
/// and reparse leaves are refused.
/// </summary>
public class MoveToRecycleBinTests
{
    private static string NewSandbox()
    {
        string sandbox = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo_RecycleTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);
        return sandbox;
    }

    /// <summary>Best-effort: pull the test file back out of the Recycle Bin ($I/$R pair).</summary>
    private static void TryRestoreFromRecycleBin(string originalPath)
    {
        try
        {
            string root = Path.GetPathRoot(originalPath)!;
            string binRoot = Path.Combine(root, "$Recycle.Bin");
            if (!Directory.Exists(binRoot))
            {
                return;
            }

            foreach (string sidDir in Directory.EnumerateDirectories(binRoot))
            {
                foreach (string infoFile in Directory.EnumerateFiles(sidDir, "$I*"))
                {
                    byte[] raw = File.ReadAllBytes(infoFile);
                    if (raw.Length < 28)
                    {
                        continue;
                    }

                    // $I v2 layout: 8B version, 8B size, 8B deletion FILETIME, then UTF-16LE path.
                    string recorded = Encoding.Unicode.GetString(raw, 24, raw.Length - 24).TrimEnd('\0');
                    if (!string.Equals(recorded, Path.GetFullPath(originalPath), StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string dataFile = Path.Combine(sidDir, "$R" + Path.GetFileName(infoFile)[2..]);
                    if (File.Exists(dataFile))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(originalPath)!);
                        File.Move(dataFile, originalPath, overwrite: true);
                        File.Delete(infoFile);
                    }

                    return;
                }
            }
        }
        catch
        {
            // Restoration is housekeeping only; a leftover tiny test file in the
            // Recycle Bin is harmless.
        }
    }

    [Fact]
    public void RealFile_IsRecycledAndReportedGone()
    {
        string sandbox = NewSandbox();
        string file = Path.Combine(sandbox, "recycle-me-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(file, "deltempo recycle helper probe");

            bool moved = LargeFileHunterService.MoveToRecycleBin(file);

            Assert.True(moved);
            Assert.False(File.Exists(file));
        }
        finally
        {
            TryRestoreFromRecycleBin(file);
            try { Directory.Delete(sandbox, recursive: true); } catch { }
        }
    }

    [Fact]
    public void MissingPath_ReturnsFalse()
    {
        string missing = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo_RecycleTests_missing_" + Guid.NewGuid().ToString("N") + ".tmp");

        Assert.False(LargeFileHunterService.MoveToRecycleBin(missing));
    }

    [Fact]
    public void JunctionLeaf_IsRefusedAndTargetSurvives()
    {
        string sandbox = NewSandbox();
        string targetDir = Path.Combine(sandbox, "target");
        string junction = Path.Combine(sandbox, "link");
        Directory.CreateDirectory(targetDir);
        string sentinel = Path.Combine(targetDir, "keep.txt");
        File.WriteAllText(sentinel, "precious");
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c mklink /J \"{junction}\" \"{targetDir}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi)!;
            proc.StandardOutput.ReadToEnd();
            proc.StandardError.ReadToEnd();
            proc.WaitForExit(15000);
            Assert.True(Directory.Exists(junction), "mklink /J failed in this environment.");

            bool moved = LargeFileHunterService.MoveToRecycleBin(junction);

            Assert.False(moved);
            Assert.True(File.Exists(sentinel));
        }
        finally
        {
            try { Directory.Delete(junction); } catch { }
            try { Directory.Delete(sandbox, recursive: true); } catch { }
        }
    }
}
