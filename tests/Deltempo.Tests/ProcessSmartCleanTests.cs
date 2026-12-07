using System;
using System.Collections.Generic;
using System.Linq;
using WinTempCleaner.Models;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class ProcessSmartCleanTests
{
    [Fact]
    public void IsSmartStopCandidate_RefusesProtectedAndUserApps()
    {
        Assert.False(ProcessSmartCleanService.IsSmartStopCandidate(string.Empty));
        Assert.False(ProcessSmartCleanService.IsSmartStopCandidate("svchost"));
        Assert.False(ProcessSmartCleanService.IsSmartStopCandidate("explorer.exe"));
        Assert.False(ProcessSmartCleanService.IsSmartStopCandidate("deltempo"));
        Assert.False(ProcessSmartCleanService.IsSmartStopCandidate("chrome"));
        Assert.False(ProcessSmartCleanService.IsSmartStopCandidate("spotify"));
        Assert.True(ProcessSmartCleanService.IsSmartStopCandidate("GoogleUpdate.exe"));
        Assert.True(ProcessSmartCleanService.IsSmartStopCandidate("microsoftedgeupdate"));
    }

    [Fact]
    public void Run_TrimsEligibleAppsAndStopsOnlyAllowlistedHelpers()
    {
        var trimmed = new List<string>();
        var stopped = new List<string>();
        var previousTrim = ProcessSmartCleanService.TrimOverride;
        var previousStop = ProcessSmartCleanService.TerminateOverride;
        ProcessSmartCleanService.TrimOverride = pids =>
        {
            trimmed.AddRange(pids.Select(p => p.ToString()));
            return (true, 1024);
        };
        ProcessSmartCleanService.TerminateOverride = (pids, expected) =>
        {
            stopped.AddRange(expected.Values);
            return true;
        };

        try
        {
            var candidates = new List<ProcessMemoryInfo>
            {
                new() { ProcessId = 10, ProcessName = "chrome", FriendlyName = "Chrome" },
                // A stoppable helper must also run from a protected install
                // root (Smart Clean path binding); GoogleUpdate lives in
                // Program Files (x86)\Google\Update on real machines.
                new()
                {
                    ProcessId = 20,
                    ProcessName = "GoogleUpdate",
                    FriendlyName = "Google Updater",
                    ExePath = System.IO.Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                        "Google", "Update", "GoogleUpdate.exe")
                },
                new() { ProcessId = 30, ProcessName = "svchost", FriendlyName = "System" }
            };

            var result = ProcessSmartCleanService.Run(candidates);

            Assert.Equal(2, result.Trimmed);
            Assert.Equal(2048, result.FreedBytes);
            Assert.Equal(1, result.Stopped);
            Assert.Equal(new[] { "Google Updater" }, result.StoppedNames);
            Assert.DoesNotContain("svchost", trimmed, StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            ProcessSmartCleanService.TrimOverride = previousTrim;
            ProcessSmartCleanService.TerminateOverride = previousStop;
        }
    }
}
