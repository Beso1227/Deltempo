using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class CompleteEraseTests
{
    [Fact]
    public void SelectAll_IncludesLowConfidenceTraces()
    {
        var items = new[]
        {
            new LeftoverItem { Type = LeftoverType.File, PathOrKey = "C:\\one", Confidence = LeftoverConfidence.High, IsSelected = false },
            new LeftoverItem { Type = LeftoverType.RegistryKey, PathOrKey = "HKCU\\Software\\Two", Confidence = LeftoverConfidence.Low, IsSelected = false }
        };

        CompleteEraseService.SelectAll(items);

        Assert.All(items, i => Assert.True(i.IsSelected));
    }

    [Fact]
    public void Preflight_DeselectsBlockedItemsAndReportsWhy()
    {
        var items = new[]
        {
            new LeftoverItem { Type = LeftoverType.File, PathOrKey = string.Empty, IsSelected = true }
        };

        var blocked = CompleteEraseService.Preflight(items, null);

        Assert.Single(blocked);
        Assert.False(items[0].IsSelected);
        Assert.Contains("no path", blocked[0].Reason);
    }

    [Fact]
    public void TouchesSystemState_OnlyForSystemVectors()
    {
        Assert.False(CompleteEraseService.TouchesSystemState(new[]
        {
            new LeftoverItem { Type = LeftoverType.File, PathOrKey = "C:\\a", IsSelected = true }
        }));
        Assert.True(CompleteEraseService.TouchesSystemState(new[]
        {
            new LeftoverItem { Type = LeftoverType.EnvironmentPath, PathOrKey = "HKCU\\Environment", IsSelected = true }
        }));
    }

    [Fact]
    public async Task AlreadyCancelled_EraseAbortsBeforeDeleting()
    {
        var items = new[] { new LeftoverItem { Type = LeftoverType.File, PathOrKey = "C:\\a" } };
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await CompleteEraseService.RunAsync(
            items, null, new CompleteEraseOptions(), null, cts.Token);

        Assert.Contains("Cancelled before purge", result.AbortReason);
        Assert.Equal(0, result.Purge.ItemsPurgedCount);
    }
}
