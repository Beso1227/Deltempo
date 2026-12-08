using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class AutoCleanPolicyTests : IDisposable
{
    private readonly string _historyDir;

    private static readonly DateTime Now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    public AutoCleanPolicyTests()
    {
        _historyDir = Path.Combine(Path.GetTempPath(), "Deltempo_AutoCleanHist_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_historyDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            if (Directory.Exists(_historyDir))
            {
                Directory.Delete(_historyDir, recursive: true);
            }
        }
        catch
        {
            // Best-effort sandbox cleanup.
        }
    }

    private static AppSettings RailsOn()
    {
        return new AppSettings
        {
            AutoCleanPreviewFirstRun = true,
            AutoCleanMaxBytesPerRun = 10L * 1024 * 1024 * 1024,
            AutoCleanMaxBytesPerWeek = 20L * 1024 * 1024 * 1024,
            AutoCleanAskAboveBytes = 5L * 1024 * 1024 * 1024,
        };
    }

    [Fact]
    public void EvaluateStart_FirstRunIsPreviewOnly()
    {
        var gate = AutoCleanPolicyService.EvaluateStart(
            RailsOn(), new List<AutoCleanRunRecord>(), Now);

        Assert.Equal(AutoCleanGateDecision.PreviewOnly, gate.Decision);
    }

    [Fact]
    public void EvaluateStart_AfterPreviewRunProceeds()
    {
        var history = new List<AutoCleanRunRecord>
        {
            new() { Utc = Now.AddDays(-1), WasPreview = true },
        };

        var gate = AutoCleanPolicyService.EvaluateStart(RailsOn(), history, Now);

        Assert.Equal(AutoCleanGateDecision.Allow, gate.Decision);
    }

    [Fact]
    public void EvaluateStart_PreviewDisabledAllowsFirstRun()
    {
        var settings = RailsOn();
        settings.AutoCleanPreviewFirstRun = false;

        var gate = AutoCleanPolicyService.EvaluateStart(settings, new List<AutoCleanRunRecord>(), Now);

        Assert.Equal(AutoCleanGateDecision.Allow, gate.Decision);
    }

    [Fact]
    public void EvaluateStart_WeeklyCapBlocks()
    {
        var history = new List<AutoCleanRunRecord>
        {
            new() { Utc = Now.AddDays(-1), FreedBytes = 21L * 1024 * 1024 * 1024 },
            new() { Utc = Now.AddDays(-10), FreedBytes = 100L * 1024 * 1024 * 1024 },
        };

        var gate = AutoCleanPolicyService.EvaluateStart(RailsOn(), history, Now);

        Assert.Equal(AutoCleanGateDecision.WeeklyCapReached, gate.Decision);
    }

    [Fact]
    public void EvaluateStart_OldRunsDoNotCountTowardWeeklyCap()
    {
        var history = new List<AutoCleanRunRecord>
        {
            new() { Utc = Now.AddDays(-8), FreedBytes = 500L * 1024 * 1024 * 1024 },
        };

        var gate = AutoCleanPolicyService.EvaluateStart(RailsOn(), history, Now);

        Assert.Equal(AutoCleanGateDecision.Allow, gate.Decision);
    }

    [Fact]
    public void ShouldStop_PerRunCapAndAskAboveBothStop()
    {
        var settings = RailsOn();

        Assert.False(AutoCleanPolicyService.ShouldStopBeforeNextTarget(settings, 100).ShouldStop);
        // 6 GB > ask-above 5 GB stops before the 10 GB per-run cap.
        Assert.True(AutoCleanPolicyService.ShouldStopBeforeNextTarget(
            settings, 6L * 1024 * 1024 * 1024).ShouldStop);
        Assert.True(AutoCleanPolicyService.ShouldStopBeforeNextTarget(
            settings, 11L * 1024 * 1024 * 1024).ShouldStop);
    }

    [Fact]
    public void ShouldStop_ZeroCapsDisableRails()
    {
        var settings = new AppSettings
        {
            AutoCleanMaxBytesPerRun = 0,
            AutoCleanMaxBytesPerWeek = 0,
            AutoCleanAskAboveBytes = 0,
        };

        Assert.False(AutoCleanPolicyService.ShouldStopBeforeNextTarget(
            settings, long.MaxValue / 2).ShouldStop);
    }

    [Fact]
    public void History_RoundTripsAndCorruptFileLoadsEmpty()
    {
        AutoCleanPolicyService.RecordRun(123, 4, wasPreview: false, _historyDir, Now);
        AutoCleanPolicyService.RecordRun(0, 0, wasPreview: true, _historyDir, Now.AddMinutes(1));

        var loaded = AutoCleanPolicyService.LoadHistory(_historyDir);
        Assert.Equal(2, loaded.Count);
        Assert.Contains(loaded, r => r.FreedBytes == 123 && r.FilesCleaned == 4);
        Assert.Contains(loaded, r => r.WasPreview);

        File.WriteAllText(
            Path.Combine(_historyDir, "autoclean-history.json"), "{corrupt");
        Assert.Empty(AutoCleanPolicyService.LoadHistory(_historyDir));
    }
}
