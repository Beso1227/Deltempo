using System;
using System.Collections.Generic;
using System.Linq;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

/// <summary>What the process Smart Clean actually did — no claim about speed.</summary>
public sealed record ProcessSmartCleanResult(
    int Trimmed,
    long FreedBytes,
    int Stopped,
    IReadOnlyList<string> StoppedNames);

/// <summary>
/// Conservative, one-click process cleanup. It trims the working set of every eligible
/// background app and STOPS only a small, explicit allowlist of updater/helper processes
/// that restart on demand. It never stops a protected process, a user app, or a process
/// whose PID cannot be verified.
/// </summary>
public static class ProcessSmartCleanService
{
    // Deliberately tiny and versioned: these are redundant background updaters, not apps
    // in which a user can have unsaved work. Adding a name is a product decision, not a
    // heuristic guess from "looks heavy".
    private static readonly HashSet<string> StoppableHelperNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "googleupdate",
        "microsoftedgeupdate",
        "edgeupdate",
        "adobearm",
        "adobeupdateservice",
        "jusched",
        "jupdate"
    };

    internal static Func<IReadOnlyList<int>, (bool Ok, long FreedBytes)>? TrimOverride { get; set; }
    internal static Func<IReadOnlyList<int>, IReadOnlyDictionary<int, string>, bool>? TerminateOverride { get; set; }

    // Install roots only an administrator can write to. A stoppable helper
    // name is necessary but not sufficient: a same-named impostor planted in
    // a user-writable folder (Temp, Downloads, per-user AppData) must never
    // be tree-killed by Smart Clean.
    private static readonly string[] TrustedUpdaterRoots =
    [
        PathSecurity.NormalizeCanonicalPath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)),
        PathSecurity.NormalizeCanonicalPath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)),
        PathSecurity.NormalizeCanonicalPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows))
    ];

    /// <summary>
    /// True when <paramref name="exePath"/> lives under a protected install
    /// root (Program Files, Program Files (x86), or Windows). Anything else —
    /// including an unreadable path — is not a Smart Clean stop candidate.
    /// Internal for tests.
    /// </summary>
    internal static bool IsTrustedUpdaterPath(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return false;

        string canonical = PathSecurity.NormalizeCanonicalPath(exePath);
        if (string.IsNullOrEmpty(canonical)) return false;

        foreach (string root in TrustedUpdaterRoots)
        {
            if (!string.IsNullOrEmpty(root) && PathSecurity.IsSubpathOfCanonical(canonical, root))
            {
                return true;
            }
        }

        return false;
    }

    private static string Normalize(string name) =>
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    public static bool IsSmartStopCandidate(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        string clean = Normalize(processName.Trim());
        return !ProcessOptimizerService.IsProtectedProcess(clean) && StoppableHelperNames.Contains(clean);
    }

    public static ProcessSmartCleanResult Run(IEnumerable<ProcessMemoryInfo> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        int trimmed = 0;
        long freed = 0;
        var stopped = new List<string>();

        foreach (var app in candidates)
        {
            if (app == null || ProcessOptimizerService.IsProtectedProcess(app.ProcessName)) continue;

            var pids = app.ProcessIds.Count > 0 ? app.ProcessIds.ToList() : new List<int> { app.ProcessId };
            if (pids.Count == 0) continue;

            try
            {
                // PID-reuse defence: pin each PID to the name we inspected, for
                // both the trim and any stop below.
                var expected = pids.ToDictionary(pid => pid, _ => app.ProcessName);

                var (ok, bytes) = TrimOverride != null
                    ? TrimOverride(pids)
                    : ProcessOptimizerService.TrimProcessMemoryEx(pids, expected);
                if (ok)
                {
                    trimmed++;
                    freed += Math.Max(0, bytes);
                }

                // Name allowlist AND protected install location: a same-named
                // impostor in a user-writable folder is trimmed like any app
                // but never stopped.
                if (!IsSmartStopCandidate(app.ProcessName) || !IsTrustedUpdaterPath(app.ExePath)) continue;

                bool stoppedOk = TerminateOverride != null
                    ? TerminateOverride(pids, expected)
                    : ProcessOptimizerService.SafeTerminateProcess(pids, expected);
                if (stoppedOk) stopped.Add(app.DisplayName);
            }
            catch (Exception ex)
            {
                LiveDiagnostics.Event("smartclean", "error", new { app = app.DisplayName, message = ex.Message });
            }
        }

        var result = new ProcessSmartCleanResult(trimmed, freed, stopped.Count, stopped);
        LiveDiagnostics.Event("smartclean", "end", new
        {
            trimmed = result.Trimmed,
            freedBytes = result.FreedBytes,
            stopped = result.Stopped,
            names = result.StoppedNames
        });
        return result;
    }
}
