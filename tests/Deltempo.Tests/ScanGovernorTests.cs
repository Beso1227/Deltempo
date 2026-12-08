using System;
using WinTempCleaner.Core.Diagnostics;
using Xunit;

namespace Deltempo.Tests;

public class ScanGovernorTests
{
    [Fact]
    public void ResolveEffective_ExplicitModesPassThrough()
    {
        Assert.Equal(ScanBudgetMode.Eco, ScanGovernor.ResolveEffective(ScanBudgetMode.Eco, true, true));
        Assert.Equal(ScanBudgetMode.Balanced, ScanGovernor.ResolveEffective(ScanBudgetMode.Balanced, false, false));
        Assert.Equal(ScanBudgetMode.Turbo, ScanGovernor.ResolveEffective(ScanBudgetMode.Turbo, true, true));
    }

    [Theory]
    [InlineData(false, false, ScanBudgetMode.Turbo)]
    [InlineData(true, false, ScanBudgetMode.Balanced)]
    [InlineData(true, true, ScanBudgetMode.Eco)]
    [InlineData(false, true, ScanBudgetMode.Eco)]
    public void ResolveEffective_AutomaticFollowsBatteryState(bool onBattery, bool critical, ScanBudgetMode expected)
    {
        Assert.Equal(expected, ScanGovernor.ResolveEffective(ScanBudgetMode.Automatic, onBattery, critical));
    }

    [Fact]
    public void DegreeFor_IsBoundedBetweenOneAndCoreCount()
    {
        int cores = ScanGovernor.LogicalProcessorCount;
        foreach (ScanBudgetMode mode in Enum.GetValues<ScanBudgetMode>())
        {
            if (mode == ScanBudgetMode.Automatic)
            {
                continue;
            }

            int degree = ScanGovernor.DegreeFor(mode);
            Assert.InRange(degree, 1, cores);
        }
    }

    [Fact]
    public void DegreeFor_TurboNeverExceedsCoresAndEcoNeverExceedsTurbo()
    {
        int eco = ScanGovernor.DegreeFor(ScanBudgetMode.Eco);
        int turbo = ScanGovernor.DegreeFor(ScanBudgetMode.Turbo);

        Assert.True(eco <= turbo, $"Eco ({eco}) must not exceed Turbo ({turbo}).");
        Assert.True(turbo <= ScanGovernor.LogicalProcessorCount);
    }

    [Fact]
    public void CreateOptions_CarriesTokenAndSaneDegree()
    {
        using var cts = new System.Threading.CancellationTokenSource();
        var options = ScanGovernor.CreateOptions(
            ScanBudgetMode.Automatic, cts.Token,
            onBatteryOverride: false, criticalBatteryOverride: false);

        Assert.Equal(cts.Token, options.CancellationToken);
        Assert.Equal(ScanGovernor.DegreeFor(ScanBudgetMode.Turbo), options.MaxDegreeOfParallelism);
    }
}
