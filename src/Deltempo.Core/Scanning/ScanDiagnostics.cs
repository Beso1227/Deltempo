using System;
using WinTempCleaner.Models;

namespace WinTempCleaner.Core.Scanning;

/// <summary>
/// Shared shaping of the scan's diagnostic breadcrumbs. Both shells log the same slow
/// volume-resolution message; keeping the threshold and wording here prevents drift.
/// </summary>
public static class ScanDiagnostics
{
    public const double MinVolumeResolutionMs = 50;

    public static void ReportSlowVolumeResolution(
        string volume,
        TimeSpan elapsed,
        Action<string, LogLevel> log,
        LogLevel level = LogLevel.Info)
    {
        if (log == null) return;

        if (elapsed.TotalMilliseconds >= MinVolumeResolutionMs)
        {
            log($"[Scan timing] Volume resolution '{volume}' took {elapsed.TotalMilliseconds:N0} ms", level);
        }
    }
}
