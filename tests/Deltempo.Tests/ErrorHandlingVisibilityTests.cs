using System;
using System.IO;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Destructive paths must not swallow failures silently: a user is told "not deleted" but
/// the reason has to reach diagnostics. Pins the two helper areas converted from bare
/// <c>catch { }</c> to Trace-logged catches.
/// </summary>
public class ErrorHandlingVisibilityTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "deltempo.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir.FullName;
    }

    [Fact]
    public void DestructiveHelpers_DoNotSwallowFailuresSilently()
    {
        string forceDelete = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Deltempo.Core", "Cleaning", "ForceDeleteEngine.cs"));
        Assert.DoesNotContain("catch { }", forceDelete);
        Assert.Contains("[ForceDelete] Size/locker probe failed", forceDelete);
        Assert.Contains("[ForceDelete] Directory size walk skipped", forceDelete);

        string cleaner = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Deltempo.Core", "Services", "CleanerService.cs"));
        int start = cleaner.IndexOf("Respect the user's Send-to-Recycle-Bin choice", StringComparison.Ordinal);
        Assert.True(start >= 0, "Residual purge block was not found.");
        string block = cleaner[start..];
        int end = block.IndexOf("if (ok)", StringComparison.Ordinal);
        if (end > 0) block = block[..end];
        Assert.DoesNotContain("catch { }", block);
        Assert.Contains("Residual locker sweep failed", block);
        // Locker termination is delegated to the pinned helper, whose sink
        // (SafeTerminateProcess) traces every refusal/failure path.
        Assert.Contains("TerminateLockersPinned", block);
    }
}
