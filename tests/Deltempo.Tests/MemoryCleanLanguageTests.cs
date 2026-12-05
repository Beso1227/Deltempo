using System;
using System.Linq;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// The memory buttons must speak plainly: no "flush"/"purge", and Smart Clean must
/// stay away from the areas that write dirty pages, need elevation or stall registry.
/// </summary>
public class MemoryCleanLanguageTests
{
    [Fact]
    public void EveryMemoryArea_HasPlainButtonText()
    {
        foreach (MemoryTargetType target in MemoryOptimizerService.AllTargetTypes())
        {
            var snapshot = new MemoryAreaSnapshot { Target = target };

            Assert.False(string.IsNullOrWhiteSpace(snapshot.ActionLabel), $"{target} has no action label");
            Assert.DoesNotContain("flush", snapshot.ActionLabel, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("purge", snapshot.ActionLabel, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("flush", snapshot.ActionHelp, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("purge", snapshot.ActionHelp, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void SmartClean_OnlyTouchesCachedPagesAndWorkingSets()
    {
        var targets = MemoryOptimizerService.SafeSmartTargetTypes();

        Assert.Contains(MemoryTargetType.WorkingSet, targets);
        Assert.Contains(MemoryTargetType.StandbyList, targets);
        Assert.Contains(MemoryTargetType.SystemFileCache, targets);
        Assert.DoesNotContain(MemoryTargetType.ModifiedPageList, targets);
        Assert.DoesNotContain(MemoryTargetType.ModifiedFileCache, targets);
        Assert.DoesNotContain(MemoryTargetType.RegistryCache, targets);
    }
}
