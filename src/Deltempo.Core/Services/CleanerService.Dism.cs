using System.Diagnostics;
using System.IO;
using System.Threading;
using WinTempCleaner.Core.Abstractions;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

public partial class CleanerService
{
    /// <summary>
    /// Reclaims superseded Windows component-store payloads through DISM.
    /// </summary>
    /// <param name="resetBase">
    /// When true, appends <c>/ResetBase</c>: this is what Disk Cleanup's "Windows Update
    /// Cleanup" does, and it makes every installed update permanently non-uninstallable.
    /// The interactive scope passes true only after the user selects it explicitly; the
    /// autonomous deep-clean stage leaves it false.
    /// </param>
    /// <remarks>
    /// The previous implementation redirected stdout/stderr, never read either pipe, and
    /// then called WaitForExit(180_000). A servicing run produces far more output than a
    /// pipe buffer holds, so the child could block forever on a full pipe while the parent
    /// waited on it. It also read ExitCode before proving the process had exited. This now
    /// goes through SystemProcessRunner, which drains both streams concurrently and
    /// enforces the timeout for real.
    /// </remarks>
    public static Task<(bool Success, long ReclaimedBytes, string Message)> RunDismComponentCleanupAsync(
        Action<string, LogLevel>? logAction = null,
        CancellationToken ct = default,
        bool resetBase = false)
        => RunDismComponentCleanupCoreAsync(logAction, ct, resetBase, null, null, null);

    /// <summary>
    /// The seams exist so the number of servicing invocations can be pinned by tests:
    /// /AnalyzeComponentStore and /StartComponentCleanup are both long-running, and the
    /// cleanup path used to pay for three of them in a row.
    /// </summary>
    internal static async Task<(bool Success, long ReclaimedBytes, string Message)> RunDismComponentCleanupCoreAsync(
        Action<string, LogLevel>? logAction,
        CancellationToken ct,
        bool resetBase,
        Func<CancellationToken, Task<ComponentStoreAnalysis?>>? analyzer,
        Func<string, string, TimeSpan, CancellationToken, Task<ProcessExecutionResult>>? runner,
        Func<bool>? isAdmin)
    {
        if (!(isAdmin?.Invoke() ?? ElevationService.IsRunAsAdmin()))
        {
            return (false, 0, "Administrator privileges required to run Component Store cleanup.");
        }

        string dismPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "dism.exe");
        if (!File.Exists(dismPath)) return (false, 0, "dism.exe not found");

        try
        {
            logAction?.Invoke(
                resetBase
                    ? "Purging all superseded Windows update payloads via DISM (/StartComponentCleanup /ResetBase)..."
                    : "Initiating Windows Component Store (WinSxS) deep cleanup via DISM (purging superseded updates)...",
                LogLevel.Info);

            // Analysis is advisory: if DISM cannot report the store size the cleanup still
            // proceeds, and the reclaimed figure is reported as zero rather than invented.
            var before = await (analyzer ?? (c => DismComponentStoreAnalyzer.AnalyzeAsync(c)))(ct).ConfigureAwait(false);

            string arguments = resetBase
                ? "/English /Online /Cleanup-Image /StartComponentCleanup /ResetBase /NoRestart"
                : "/English /Online /Cleanup-Image /StartComponentCleanup /NoRestart";

            // Servicing a large component store legitimately takes tens of minutes; the
            // bound exists so a wedged servicing stack cannot hang the app forever.
            var run = runner ?? ((file, args, timeout, token) =>
                SystemProcessRunner.Instance.RunAsync(file, args, timeout, token));
            var result = await run(dismPath, arguments, TimeSpan.FromMinutes(60), ct).ConfigureAwait(false);

            // 3010 is ERROR_SUCCESS_REBOOT_REQUIRED: cleanup completed, reboot to finish.
            if (result.TimedOut || (result.ExitCode != 0 && result.ExitCode != 3010))
            {
                string detail = LastMeaningfulLine(result.StandardOutput, result.StandardError);
                logAction?.Invoke(
                    $"DISM component cleanup failed ({(result.TimedOut ? "timed out" : $"exit code {result.ExitCode}")})" +
                    (detail.Length > 0 ? $": {detail}" : "."),
                    LogLevel.Warning);
                return (false, 0, result.TimedOut ? "DISM timed out." : $"DISM exit code: {result.ExitCode}");
            }

            DismComponentStoreAnalyzer.InvalidateCache();

            if (result.ExitCode == 3010)
            {
                // Cleanup registered but only finishes at reboot, so the reclaimable
                // figure cannot be measured yet. Report zero rather than the pre-clean
                // estimate: that estimate is logical payload size (superseded payloads
                // are largely hardlinked to installed components), so reporting it as
                // reclaimed routinely overstates what reached the volume's free space -
                // a 2.4 GB estimate was reported "reclaimed" while the post-clean
                // analysis still showed the same 2.4 GB reclaimable. The next scan
                // after reboot measures the real result.
                logAction?.Invoke(
                    "Windows Component Store cleanup completed. A reboot is required to finish; re-run the analysis afterwards to measure the result.",
                    LogLevel.Success);
                return (true, 0, "Component store cleaned successfully. Reboot required to finish.");
            }

            // Measure, don't estimate: re-analyze and report the delta in DISM's own
            // reclaimable figure. This costs a second multi-minute servicing run, but
            // the alternative - reporting the pre-clean estimate as freed bytes -
            // claims space that never left the disk (see the 3010 note above). The
            // post-clean analysis is cached, so the following scan reuses it instead
            // of paying for a third run.
            var after = await (analyzer ?? (c => DismComponentStoreAnalyzer.AnalyzeAsync(c)))(ct).ConfigureAwait(false);
            long reclaimed = before != null && after != null
                ? Math.Max(0, before.EstimatedReclaimableBytes - after.EstimatedReclaimableBytes)
                : 0;

            if (before != null && after != null)
            {
                logAction?.Invoke(
                    $"Windows Component Store cleanup completed: {TargetFolderInfo.FormatBytes(reclaimed)} reclaimed (measured).",
                    LogLevel.Success);
            }
            else
            {
                logAction?.Invoke(
                    "Windows Component Store cleanup completed (reclaimed size could not be measured).",
                    LogLevel.Success);
            }
            return (true, reclaimed, "Component store cleaned successfully.");
        }
        catch (OperationCanceledException)
        {
            logAction?.Invoke("DISM component cleanup was cancelled.", LogLevel.Warning);
            throw;
        }
        catch (Exception ex)
        {
            logAction?.Invoke($"DISM execution note: {ex.Message}", LogLevel.Warning);
            return (false, 0, ex.Message);
        }
    }

    private static string LastMeaningfulLine(string stdout, string stderr)
    {
        foreach (string raw in (stdout + "\n" + stderr).Split('\n').Reverse())
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("===", StringComparison.Ordinal) || line.StartsWith("---", StringComparison.Ordinal)) continue;
            return line.Length > 240 ? line[..240] : line;
        }

        return string.Empty;
    }

    public static (long UsedBytes, int SnapshotCount) QueryShadowStorageInfo()
    {
        var (usedBytes, snapshotCount, _) = QueryShadowStorageInfoCore();
        return (usedBytes, snapshotCount);
    }

    /// <summary>
    /// Runs both vssadmin queries and reports whether they actually succeeded.
    /// Callers that treat (0, 0) as "nothing to clean" must use the Ok flag: a failed
    /// query is not an empty shadow store.
    /// </summary>
    internal static (long UsedBytes, int SnapshotCount, bool Ok) QueryShadowStorageInfoCore()
    {
        var (usedBytes, snapshotCount, ok, _) = QueryShadowStorageInfoDetailed();
        return (usedBytes, snapshotCount, ok);
    }

    /// <summary>
    /// The repair-aware query: when vssadmin fails because the VSS service is stopped
    /// (its default start mode is Manual, so an idle machine legitimately has it down),
    /// start VSS + the software shadow-copy provider and ask once more before giving
    /// up. The failure detail is carried through so the card can show vssadmin's own
    /// words instead of a generic "query failed" — the previous implementation
    /// discarded stderr entirely, which made this exact failure undiagnosable.
    /// </summary>
    internal static (long UsedBytes, int SnapshotCount, bool Ok, string Detail) QueryShadowStorageInfoDetailed()
    {
        var first = QueryShadowStorageCore();
        if (first.Ok || !LooksLikeShadowServiceDown(first.Detail))
        {
            return first;
        }

        TryStartShadowCopyServices();
        var retry = QueryShadowStorageCore();
        return retry.Ok || !string.IsNullOrWhiteSpace(retry.Detail) ? retry : first;
    }

    private static (long UsedBytes, int SnapshotCount, bool Ok, string Detail) QueryShadowStorageCore()
    {
        if (!ElevationService.IsRunAsAdmin())
        {
            return (0, 0, false, "Administrator privileges are required to query Volume Shadow Copy storage.");
        }

        long usedBytes = 0;
        int count = 0;
        bool storageOk = false;
        bool shadowsOk = false;
        string detail = string.Empty;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "vssadmin.exe"),
                Arguments = "list shadowstorage",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var proc = Process.Start(psi);
            if (proc != null)
            {
                var (exitCode, output, timedOut) = RunVssadminCapture(proc, TimeSpan.FromSeconds(10));
                storageOk = IsSuccessfulVssadminQuery(exitCode, output, timedOut);
                if (!storageOk) detail = DescribeVssadminFailure(exitCode, output, timedOut);

                foreach (var line in output.Split('\n'))
                {
                    if (line.Contains("Used Shadow Copy Storage", StringComparison.OrdinalIgnoreCase) ||
                        (line.Contains("Used", StringComparison.OrdinalIgnoreCase) && line.Contains("Storage", StringComparison.OrdinalIgnoreCase)))
                    {
                        var parts = line.Split(':');
                        if (parts.Length >= 2)
                        {
                            var sizePart = parts[1].Split('(')[0].Trim();
                            usedBytes += ParseSizeStringToBytes(sizePart);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Deltempo.Cleaner] Vssadmin query shadowstorage failed: {ex.Message}");
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "vssadmin.exe"),
                Arguments = "list shadows",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var proc = Process.Start(psi);
            if (proc != null)
            {
                var (exitCode, output, timedOut) = RunVssadminCapture(proc, TimeSpan.FromSeconds(10));
                shadowsOk = IsSuccessfulVssadminQuery(exitCode, output, timedOut);
                if (!shadowsOk && string.IsNullOrEmpty(detail)) detail = DescribeVssadminFailure(exitCode, output, timedOut);

                foreach (var line in output.Split('\n'))
                {
                    // "Shadow Copy Set ID:" also contains "Shadow Copy " but not the exact
                    // "Shadow Copy ID:" marker; count only individual copies.
                    if (line.Contains("Shadow Copy ID:", StringComparison.OrdinalIgnoreCase))
                    {
                        count++;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Deltempo.Cleaner] Vssadmin query shadows failed: {ex.Message}");
        }

        bool ok = storageOk && shadowsOk;
        return (usedBytes, Math.Max(count, usedBytes > 0 ? 1 : 0), ok, ok ? string.Empty : detail);
    }

    /// <summary>
    /// Runs a started vssadmin process to completion, draining stdout AND stderr
    /// concurrently (stderr is where vssadmin reports its errors; the shared drain
    /// helper reads it and throws it away). Returns the combined output.
    /// </summary>
    private static (int ExitCode, string Output, bool TimedOut) RunVssadminCapture(Process proc, TimeSpan timeout)
    {
        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();

        bool timedOut = false;
        if (!proc.WaitForExit(timeout))
        {
            timedOut = true;
            try { proc.Kill(entireProcessTree: true); } catch { /* already gone */ }
            proc.WaitForExit(2000);
        }

        string stdout = stdoutTask.GetAwaiter().GetResult();
        string stderr = stderrTask.GetAwaiter().GetResult();
        int exitCode = timedOut ? -1 : proc.ExitCode;
        string combined = string.IsNullOrWhiteSpace(stderr) ? stdout : stdout + "\n" + stderr;
        return (exitCode, combined, timedOut);
    }

    /// <summary>
    /// vssadmin exits non-zero for "no shadow copies exist" on some Windows builds even
    /// though the query itself worked and the correct answer is an empty store. That
    /// message is a successful zero, not a failure.
    /// </summary>
    private static bool IsSuccessfulVssadminQuery(int exitCode, string output, bool timedOut)
    {
        if (timedOut) return false;
        if (exitCode == 0) return true;
        return output.Contains("No items found", StringComparison.OrdinalIgnoreCase);
    }

    private static string DescribeVssadminFailure(int exitCode, string output, bool timedOut)
    {
        if (timedOut) return "vssadmin did not answer within 10 seconds.";

        string? fallback = null;
        foreach (string rawLine in output.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("vssadmin", StringComparison.OrdinalIgnoreCase)) continue;
            if (line.StartsWith("(C) Copyright", StringComparison.OrdinalIgnoreCase)) continue;
            if (line.StartsWith("Error", StringComparison.OrdinalIgnoreCase)) return line;
            fallback ??= line;
        }

        return fallback ?? $"vssadmin failed with exit code {exitCode}.";
    }

    private static bool LooksLikeShadowServiceDown(string detail) =>
        detail.Contains("service", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("not running", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("0x80070422", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("0x80041315", StringComparison.OrdinalIgnoreCase);

    /// <summary>Starts VSS and its software provider (both Manual-start by default).</summary>
    private static void TryStartShadowCopyServices()
    {
        foreach (string service in new[] { "VSS", "swprv" })
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "sc.exe"),
                    Arguments = $"start {service}",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                proc?.WaitForExit(5000);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Deltempo.Cleaner] Starting shadow-copy service {service} failed: {ex.Message}");
            }
        }

        Thread.Sleep(1500);
    }

    public static long ParseSizeStringToBytes(string sizeStr)
    {
        ArgumentNullException.ThrowIfNull(sizeStr);

        try
        {
            var trimmed = sizeStr.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) return 0;

            double multiplier = 1;
            if (trimmed.EndsWith("TB", StringComparison.OrdinalIgnoreCase)) multiplier = 1024L * 1024 * 1024 * 1024;
            else if (trimmed.EndsWith("GB", StringComparison.OrdinalIgnoreCase)) multiplier = 1024L * 1024 * 1024;
            else if (trimmed.EndsWith("MB", StringComparison.OrdinalIgnoreCase)) multiplier = 1024L * 1024;
            else if (trimmed.EndsWith("KB", StringComparison.OrdinalIgnoreCase)) multiplier = 1024L;
            else if (trimmed.EndsWith("B", StringComparison.OrdinalIgnoreCase)) multiplier = 1;

            var numberPart = new string(trimmed.TakeWhile(c => char.IsDigit(c) || c == '.' || c == ',').ToArray())
                .Replace(',', '.');

            if (double.TryParse(numberPart, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double val))
            {
                return (long)(val * multiplier);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Deltempo.Cleaner] ParseSizeStringToBytes note: {ex.Message}");
        }
        return 0;
    }

    public static async Task<(bool Success, long ReclaimedBytes, string Message)> CleanRestorePointsAsync(
        bool purgeAll = false,
        Action<string, LogLevel>? logAction = null,
        CancellationToken ct = default)
    {
        if (!ElevationService.IsRunAsAdmin())
        {
            return (false, 0, "Administrator privileges required to manage restore points.");
        }

        return await Task.Run(() =>
        {
            try
            {
                var before = QueryShadowStorageInfoDetailed();
                if (!before.Ok)
                {
                    string message = string.IsNullOrWhiteSpace(before.Detail)
                        ? "Could not query Volume Shadow Copy storage."
                        : $"Could not query Volume Shadow Copy storage: {before.Detail}";
                    logAction?.Invoke("Could not query shadow storage; refusing to claim restore points were cleaned.", LogLevel.Warning);
                    return (false, 0, message);
                }

                if (before.UsedBytes == 0 && before.SnapshotCount == 0)
                {
                    logAction?.Invoke("Checked System Restore Points: No shadow copies found (0 bytes).", LogLevel.Info);
                    return (true, 0, "No restore points found to delete.");
                }

                logAction?.Invoke(purgeAll
                    ? "Purging all Volume Shadow Copies & System Restore Points..."
                    : "Purging older System Restore Points (safely preserving newest restore point)...", LogLevel.Info);

                string systemDrive = Path.GetPathRoot(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "C:\\";
                string driveLetter = systemDrive.TrimEnd('\\');
                string args = purgeAll
                    ? "delete shadows /all /quiet"
                    : $"delete shadows /for={driveLetter} /oldest /quiet";

                var psi = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "vssadmin.exe"),
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return (false, 0, "Could not start vssadmin.exe");

                // Poll in slices so caller cancellation and the 30-second bound
                // are both honored. On either, kill the child tree: disposing
                // the Process handle does not terminate it, and a detached
                // vssadmin would keep deleting shadow copies after the caller
                // has moved on (and ExitCode on a still-running process throws).
                bool exited = WaitForExitOrKill(proc, TimeSpan.FromSeconds(30), ct, out bool cancelled);
                if (cancelled)
                {
                    logAction?.Invoke("Restore point deletion cancelled; stopped vssadmin.", LogLevel.Warning);
                    return (false, 0, "Operation cancelled.");
                }
                if (!exited)
                {
                    logAction?.Invoke("vssadmin did not finish within 30 seconds; stopped it and claiming no reclaimed space.", LogLevel.Warning);
                    return (false, 0, "vssadmin timed out and was stopped.");
                }

                var after = QueryShadowStorageInfoDetailed();
                // Report only the measured shadow-storage delta. The previous fallback
                // claimed the entire pre-clean usage whenever the delta measured zero
                // (the same phantom-by-estimate pattern as the DISM component cleanup):
                // if vssadmin deleted nothing, the volume's free space did not move,
                // and the report must say so.
                long reclaimed = after.Ok ? Math.Max(0, before.UsedBytes - after.UsedBytes) : 0;
                if (proc.ExitCode != 0)
                {
                    logAction?.Invoke(
                        $"vssadmin exited with code {proc.ExitCode}; restore point cleanup did not succeed.",
                        LogLevel.Warning);
                    return (false, reclaimed, $"vssadmin failed with exit code {proc.ExitCode}.");
                }

                if (!after.Ok)
                {
                    logAction?.Invoke("vssadmin finished but shadow storage could not be re-queried; not claiming reclaimed space.", LogLevel.Warning);
                    return (false, 0, "Could not verify shadow storage after cleanup.");
                }

                logAction?.Invoke($"Restore points cleanup finished: {TargetFolderInfo.FormatBytes(reclaimed)} reclaimed.", LogLevel.Success);
                return (true, reclaimed, "Restore points cleaned successfully.");
            }
            catch (Exception ex)
            {
                logAction?.Invoke($"Error cleaning restore points: {ex.Message}", LogLevel.Warning);
                return (false, 0, ex.Message);
            }
        }, ct);
    }

    /// <summary>
    /// Waits for <paramref name="proc"/> to exit, polling in slices so caller
    /// cancellation and the timeout are both observed. On cancellation or
    /// timeout the process tree is killed. Returns true only when the process
    /// exited on its own (safe to read ExitCode); <paramref name="cancelled"/>
    /// distinguishes the two failure exits.
    /// </summary>
    private static bool WaitForExitOrKill(Process proc, TimeSpan timeout, CancellationToken ct, out bool cancelled)
    {
        cancelled = false;
        DateTime deadline = DateTime.UtcNow + timeout;

        while (true)
        {
            if (ct.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }

            TimeSpan remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                break;
            }

            int sliceMs = (int)Math.Min(250, Math.Max(1, remaining.TotalMilliseconds));
            if (proc.WaitForExit(sliceMs))
            {
                return true;
            }
        }

        try
        {
            if (!proc.HasExited)
            {
                proc.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // The process may have exited between the check and the kill.
        }

        return false;
    }
}
