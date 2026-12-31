using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Models;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Guards the neutral cleaning scope policy: one definition of service-managed non-folder
/// scopes shared by CleanerService and AiCleanService, and no reverse namespace dependency
/// from Writing/Cleaning/Services into the AI Clean namespace.
/// </summary>
public class CleaningScopePolicyTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Deltempo.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Theory]
    [InlineData("RecycleBin")]
    [InlineData("SystemRestorePoints")]
    [InlineData("WinUpdateCleanup")]
    [InlineData("DeviceDriverPackages")]
    public void ExcludedScopeIds_AreSharedNonVolumeFolderScopes(string scopeId)
    {
        ArgumentNullException.ThrowIfNull(scopeId);
        Assert.True(CleaningScopePolicy.IsExcludedNonFolderScopeId(scopeId));
        Assert.True(CleaningScopePolicy.IsExcludedNonFolderScopeId(scopeId.ToLowerInvariant()));

        var target = new TargetFolderInfo { Id = scopeId, Name = scopeId };
        Assert.True(CleaningScopePolicy.IsNonVolumeFolderScope(target));
    }

    [Fact]
    public void NonVolumeFolderScope_RejectsSpecialOrphanedAndNullTargets()
    {
        Assert.True(CleaningScopePolicy.IsNonVolumeFolderScope(null));
        Assert.True(CleaningScopePolicy.IsNonVolumeFolderScope(
            new TargetFolderInfo { Id = "CustomShell", IsSpecialShellTarget = true }));
        Assert.True(CleaningScopePolicy.IsNonVolumeFolderScope(
            new TargetFolderInfo { Id = "OrphanApp", IsOrphanedAppFolder = true }));

        var folder = new TargetFolderInfo { Id = "TempFiles", Name = "Temp Files" };
        Assert.False(CleaningScopePolicy.IsNonVolumeFolderScope(folder));
        Assert.False(CleaningScopePolicy.IsExcludedNonFolderScopeId(folder.Id));
        Assert.False(CleaningScopePolicy.IsExcludedNonFolderScopeId(""));
        Assert.False(CleaningScopePolicy.IsExcludedNonFolderScopeId(null));
    }

    [Fact]
    public void ExcludedScopeIds_AreDefinedOnceAndCoverAllFourServiceScopes()
    {
        Assert.Equal(4, CleaningScopePolicy.ExcludedNonFolderScopeIds.Count);
        Assert.Contains("RecycleBin", CleaningScopePolicy.ExcludedNonFolderScopeIds);
        Assert.Contains("SystemRestorePoints", CleaningScopePolicy.ExcludedNonFolderScopeIds);
        Assert.Contains("WinUpdateCleanup", CleaningScopePolicy.ExcludedNonFolderScopeIds);
        Assert.Contains("DeviceDriverPackages", CleaningScopePolicy.ExcludedNonFolderScopeIds);
    }

    [Fact]
    public void CoreCleaningAndServices_DoNotReferenceAiCleanNamespace()
    {
        string root = RepoRoot();
        string[] folders =
        {
            Path.Combine(root, "src", "Deltempo.Core", "Cleaning"),
            Path.Combine(root, "src", "Deltempo.Core", "Services"),
            Path.Combine(root, "src", "Deltempo.Core", "Safety")
        };

        var offenders = new List<string>();
        foreach (string file in folders
                     .Where(Directory.Exists)
                     .SelectMany(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories)))
        {
            string text = File.ReadAllText(file);
            if (text.Contains("WinTempCleaner.Core.AiClean", StringComparison.Ordinal))
            {
                offenders.Add(Path.GetRelativePath(root, file));
            }
        }

        Assert.True(offenders.Count == 0,
            "Core cleaning/service files must not depend on the AI Clean namespace: " +
            string.Join(", ", offenders));
    }

    [Fact]
    public void VolumeScopePolicy_MatchesFacadeBehaviour()
    {
        Assert.True(VolumeScopePolicy.TryNormalizeVolumeRoot("C:", out string normalized));
        Assert.Equal("C:\\", normalized);
        Assert.False(VolumeScopePolicy.TryNormalizeVolumeRoot(@"\\server\share", out _));
        Assert.True(VolumeScopePolicy.IsPathOnVolume(@"C:\Temp\file.tmp", "C:\\"));
        Assert.False(VolumeScopePolicy.IsPathOnVolume(@"D:\Temp\file.tmp", "C:\\"));

        List<string> filtered = VolumeScopePolicy.FilterDirectoriesForVolume(
            new[] { @"C:\Temp", @"D:\Other", @"C:\Temp" }, "C:\\");
        Assert.Equal(new[] { @"C:\Temp" }, filtered);
    }
}
