using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins the recursive-delete invariant at every user-data call site. A recursive delete
/// removes a subtree in one syscall, so a per-file protection check never runs for its
/// descendants; each call site must consult ProtectionPolicy.TryGetProtectedDescendant first.
/// </summary>
public class RecursiveDeleteSafetyTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "deltempo.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir.FullName;
    }

    private static string CoreSource(params string[] parts)
        => File.ReadAllText(Path.Combine(new[] { RepoRoot(), "src", "Deltempo.Core" }.Concat(parts).ToArray()));

    [Fact]
    public void UserDataPurges_CheckProtectedDescendantsBeforeRecursiveDelete()
    {
        string leftovers = CoreSource("Services", "RootLeftoverPurgeService.cs");
        Assert.Contains("TryGetProtectedDescendant(item.PathOrKey", leftovers);
        Assert.Equal(2, Count(leftovers, "Directory.Delete(item.PathOrKey, recursive: true)"));

        string orphans = CoreSource("Services", "CleanerService.cs");
        Assert.Contains("TryGetProtectedDescendant(folderPath", orphans);
        Assert.Contains("Directory.Delete(folderPath, recursive: true)", orphans);

        string drivers = CoreSource("Services", "WindowsDriverMaintenanceService.cs");
        Assert.Contains("TryGetProtectedDescendant(dir", drivers);
        Assert.Contains("subDir.Delete(true)", drivers);
    }

    [Fact]
    public void DriverStagingPurge_SkipsLinksAndDoesNotSwallowErrors()
    {
        string drivers = CoreSource("Services", "WindowsDriverMaintenanceService.cs");
        int start = drivers.IndexOf("PurgeDriverStagingDirectories", StringComparison.Ordinal);
        Assert.True(start >= 0, "PurgeDriverStagingDirectories was not found.");
        string method = drivers[start..];
        int end = method.IndexOf("// ─── Repository mapping", StringComparison.Ordinal);
        if (end > 0) method = method[..end];

        Assert.Contains("PathSecurity.IsReparsePointOrLink(dir)", method);
        Assert.Contains("PathSecurity.IsReparsePointOrLink(subDir.FullName)", method);
        Assert.Contains("AttributesToSkip = FileAttributes.ReparsePoint", method);
        Assert.DoesNotContain("catch { }", method);
    }

    private static int Count(string haystack, string needle)
    {
        int count = 0, index = 0;
        while ((index = haystack.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }
        return count;
    }
}
