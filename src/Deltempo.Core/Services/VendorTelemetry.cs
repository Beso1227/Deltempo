using System.Diagnostics;
using System.IO;
using System.Management;
using Microsoft.Win32;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

/// <summary>One captured pre-change state row for telemetry restore.</summary>
public class TelemetrySnapshotEntry
{
    public string ItemKey { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty; // "Service" | "Task"
    public string Name { get; set; } = string.Empty;
    public string PriorStartType { get; set; } = string.Empty; // Automatic | Manual | Disabled | Boot | System
    public bool PriorWasRunning { get; set; }
    public bool PriorEnabled { get; set; }
}

public enum TelemetryItemKind
{
    Service,
    ScheduledTask
}

/// <summary>
/// One row of the telemetry inventory: a catalogued (or heuristically detected)
/// service/task plus its live state. Pure data so the UI and tests never touch SCM.
/// </summary>
public sealed class TelemetryInventoryItem
{
    public string Key { get; init; } = string.Empty;
    public string Vendor { get; init; } = string.Empty;
    public TelemetryItemKind Kind { get; init; }
    public string Name { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string StateText { get; init; } = string.Empty;
    public string StartTypeOrEnabled { get; init; } = string.Empty;
    public string BinaryPath { get; init; } = string.Empty;
    public bool IsExact { get; init; }
    public bool CheckedByDefault { get; init; }
    public bool IsBlocklisted { get; init; }
    public bool ChangedSinceSnapshot { get; init; }
}

public sealed record TelemetryActionResult(string ItemKey, string Name, bool Success, string Message);

/// <summary>
/// The vendor-telemetry catalogue: exact-match entries are actionable and
/// pre-checked; pattern matches are flagged "likely" and unchecked. The
/// blocklist is the hard safety wall — essential device services are never
/// telemetry targets no matter what a pattern says. Invariant-tested.
/// </summary>
public static class VendorTelemetryCatalog
{
    public sealed record Entry(
        string Vendor,
        TelemetryItemKind Kind,
        string MatchName,
        bool IsExact,
        bool CheckedByDefault,
        string Note);

    /// <summary>Service internal names and display-name fragments that must never be touched.</summary>
    public static readonly string[] BlocklistedServiceNames =
    {
        "NVDisplay.ContainerLocalSystem",
        "NvContainerLocalSystem",
        "AmdExternalEvents",
        "IntelGraphicsSoftwareService",
        "IntelAudioService",
        "RstMwService",
        "WMIRegistrationService",
        "jhi_service",
        "ipfsvc",
        "dptftcs",
        "cplspcon",
        "PIEServiceNew",
        "Intel(R) Management Engine",
        "NVIDIA Display Container",
        "AMD External Events Utility",
    };

    public static bool IsBlocklistedService(string? serviceName, string? displayName)
    {
        foreach (string blocked in BlocklistedServiceNames)
        {
            if (string.Equals(serviceName, blocked, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(displayName, blocked, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public static readonly IReadOnlyList<Entry> Entries = new[]
    {
        // Intel — Computing Improvement Program (esrv). Service internal name varies
        // by DSA/OEM bundle ("esrv_svc" or the display name itself); the pattern
        // fallback in the inventory covers the display-name form as "likely".
        new Entry("Intel", TelemetryItemKind.Service, "esrv_svc", true, true,
            "Intel Computing Improvement Program telemetry agent."),
        new Entry("Intel", TelemetryItemKind.Service, "Intel(R) Computing Improvement Program", true, true,
            "Intel Computing Improvement Program telemetry agent (display-name installs)."),

        // NVIDIA — legacy container service; telemetry tasks by exact name fragments.
        new Entry("NVIDIA", TelemetryItemKind.Service, "NvTelemetryContainer", true, true,
            "Legacy NVIDIA Telemetry Container service (pre-container drivers)."),
        new Entry("NVIDIA", TelemetryItemKind.Service, "FvSvc", true, false,
            "NVIDIA FrameView SDK frame-statistics collection. Optional."),
        new Entry("NVIDIA", TelemetryItemKind.ScheduledTask, "NvTmMon", true, true,
            "NVIDIA telemetry monitor task."),
        new Entry("NVIDIA", TelemetryItemKind.ScheduledTask, "NvTmRep", true, true,
            "NVIDIA crash/telemetry reporter task."),

        // Microsoft — Connected User Experiences and Telemetry. Present but
        // unchecked by default: it is Windows' own, and the tool stays vendor-focused.
        new Entry("Microsoft", TelemetryItemKind.Service, "DiagTrack", true, false,
            "Connected User Experiences and Telemetry (Windows)."),

        // AMD — User Experience Program components are exact only where the internal
        // name is stable; PrivacyView variants arrive via the pattern path ("likely").
        new Entry("AMD", TelemetryItemKind.Service, "AmdUserExperienceProgram", true, true,
            "AMD User Experience Program service."),
    };

    private static readonly string[] HeuristicKeywords =
    {
        "telemetry", "analytics", "computing improvement", "user experience program",
        "privacyview", "data collection", "usage collector",
    };

    /// <summary>True when a non-catalogued service/task name looks like vendor telemetry.</summary>
    public static bool LooksLikeTelemetry(string? name, string? displayName)
    {
        foreach (string? text in new[] { name, displayName })
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            foreach (string keyword in HeuristicKeywords)
            {
                if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Telemetry log files/directories per vendor, sized at inventory time and
    /// deleted only through the safe clean pipeline when the user opts in.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> LogPathsByVendor { get; } =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["NVIDIA"] = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NVIDIA", "NvTelemetryContainer.log"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NVIDIA Corporation", "NvTelemetry"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NVIDIA Corporation", "NvTmMon"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NVIDIA Corporation", "NvTmRep"),
            },
            ["Intel"] = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Intel", "ComputingImprovement"),
            },
        };
}

/// <summary>
/// Inventory/apply/restore engine for vendor telemetry. Services are managed via
/// `sc.exe`, tasks via `schtasks.exe` — the same capture-output pattern as the
/// vssadmin/DISM helpers — because .NET has no start-type writer and no built-in
/// Task Scheduler surface. Every change is snapshotted first (original state
/// only, never overwritten) so Restore is exact.
/// </summary>
public static class VendorTelemetryService
{
    private const int ScQueryTimeoutSeconds = 15;

    public static IReadOnlyList<TelemetryInventoryItem> Inventory()
    {
        var snapshotKeys = new HashSet<string>(
            SettingsService.Current.VendorTelemetrySnapshot.Select(s => s.ItemKey),
            StringComparer.OrdinalIgnoreCase);
        var snapshotByKey = SettingsService.Current.VendorTelemetrySnapshot
            .ToDictionary(s => s.ItemKey, StringComparer.OrdinalIgnoreCase);

        var items = new List<TelemetryInventoryItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // --- Services (CIM: no start-type writer in .NET, sc.exe does the writing) ---
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DisplayName, State, StartMode, PathName FROM Win32_Service");
            foreach (ManagementObject svc in searcher.Get())
            {
                string name = svc["Name"]?.ToString() ?? string.Empty;
                string display = svc["DisplayName"]?.ToString() ?? string.Empty;
                if (name.Length == 0) continue;
                bool blocklisted = VendorTelemetryCatalog.IsBlocklistedService(name, display);
                if (blocklisted) continue;

                var exact = VendorTelemetryCatalog.Entries.FirstOrDefault(e =>
                    e.Kind == TelemetryItemKind.Service &&
                    (string.Equals(e.MatchName, name, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(e.MatchName, display, StringComparison.OrdinalIgnoreCase)));

                bool heuristic = exact == null && VendorTelemetryCatalog.LooksLikeTelemetry(name, display);
                if (exact == null && !heuristic) continue;

                string key = $"service:{name}";
                if (!seen.Add(key)) continue;

                string startType = MapStartMode(svc["StartMode"]?.ToString()) ?? ReadStartType(name);
                bool drifted = snapshotByKey.TryGetValue(key, out TelemetrySnapshotEntry? snap) &&
                               snap != null &&
                               !string.Equals(snap.PriorStartType, "Disabled", StringComparison.OrdinalIgnoreCase) &&
                               !string.Equals(startType, "Disabled", StringComparison.OrdinalIgnoreCase);

                items.Add(new TelemetryInventoryItem
                {
                    Key = key,
                    Vendor = exact?.Vendor ?? GuessVendor(name, display),
                    Kind = TelemetryItemKind.Service,
                    Name = name,
                    DisplayName = display,
                    StateText = svc["State"]?.ToString() ?? string.Empty,
                    StartTypeOrEnabled = startType,
                    BinaryPath = SecurityScanService.ExtractExePath(svc["PathName"]?.ToString()) ?? ReadImagePath(name),
                    IsExact = exact != null,
                    CheckedByDefault = exact?.CheckedByDefault ?? false,
                    IsBlocklisted = false,
                    ChangedSinceSnapshot = snapshotKeys.Contains(key) && drifted,
                });
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] Service inventory failed: {ex.Message}");
        }

        // --- Scheduled tasks ---
        foreach (var task in ReadScheduledTasks())
        {
            bool blocklisted = VendorTelemetryCatalog.IsBlocklistedService(task.Name, task.Name);
            if (blocklisted) continue;

            var exact = VendorTelemetryCatalog.Entries.FirstOrDefault(e =>
                e.Kind == TelemetryItemKind.ScheduledTask &&
                (string.Equals(e.MatchName, task.Name, StringComparison.OrdinalIgnoreCase) ||
                 task.FullName.Contains(e.MatchName, StringComparison.OrdinalIgnoreCase)));

            bool heuristic = exact == null && VendorTelemetryCatalog.LooksLikeTelemetry(task.Name, task.FullName);
            if (exact == null && !heuristic) continue;

            string key = $"task:{task.FullName}";
            if (!seen.Add(key)) continue;

            bool drifted = snapshotByKey.TryGetValue(key, out var snap) && snap.PriorEnabled && task.Enabled;

            items.Add(new TelemetryInventoryItem
            {
                Key = key,
                Vendor = exact?.Vendor ?? GuessVendor(task.Name, task.FullName),
                Kind = TelemetryItemKind.ScheduledTask,
                Name = task.FullName,
                DisplayName = task.Name,
                StateText = task.Status,
                StartTypeOrEnabled = task.Enabled ? "Enabled" : "Disabled",
                BinaryPath = task.RunCommand,
                IsExact = exact != null,
                CheckedByDefault = exact?.CheckedByDefault ?? false,
                IsBlocklisted = false,
                ChangedSinceSnapshot = snapshotKeys.Contains(key) && drifted,
            });
        }

        return items
            .OrderBy(i => i.Vendor, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Kind)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Existing telemetry log files for the given vendors with total bytes.</summary>
    public static (List<string> Files, long TotalBytes) CollectLogFiles(IEnumerable<string> vendors)
    {
        var files = new List<string>();
        long total = 0;
        foreach (string vendor in vendors.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!VendorTelemetryCatalog.LogPathsByVendor.TryGetValue(vendor, out var paths)) continue;
            foreach (string path in paths)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        files.Add(path);
                        total += new FileInfo(path).Length;
                    }
                    else if (Directory.Exists(path))
                    {
                        foreach (string f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                        {
                            files.Add(f);
                            total += new FileInfo(f).Length;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"[Deltempo] Telemetry log scan skipped {path}: {ex.Message}");
                }
            }
        }
        return (files, total);
    }

    /// <summary>
    /// Applies the selected disables. Captures the original-only snapshot first,
    /// then continues past individual failures, reporting per item.
    /// </summary>
    public static IReadOnlyList<TelemetryActionResult> Apply(
        IReadOnlyList<TelemetryInventoryItem> selected, Action<string, LogLevel>? log = null)
    {
        ArgumentNullException.ThrowIfNull(selected);
        var results = new List<TelemetryActionResult>();
        if (selected.Count == 0) return results;

        CaptureSnapshotIfAbsent(selected);

        foreach (var item in selected)
        {
            try
            {
                if (item.IsBlocklisted)
                {
                    results.Add(new(item.Key, item.Name, false, "Essential service — never modified."));
                    continue;
                }

                (bool ok, string message) = item.Kind == TelemetryItemKind.Service
                    ? DisableService(item.Name)
                    : SetTaskEnabled(item.Name, enabled: false);

                results.Add(new(item.Key, item.Name, ok, message));
                log?.Invoke(ok
                    ? $"Telemetry disabled: {item.Name} — {message}"
                    : $"Telemetry disable failed: {item.Name} — {message}", ok ? LogLevel.Info : LogLevel.Warning);
            }
            catch (Exception ex)
            {
                results.Add(new(item.Key, item.Name, false, ex.Message));
                log?.Invoke($"Telemetry disable failed: {item.Name} — {ex.Message}", LogLevel.Warning);
            }
        }
        return results;
    }

    /// <summary>Restores one item (or all when <paramref name="itemKey"/> is null) from the snapshot.</summary>
    public static IReadOnlyList<TelemetryActionResult> Restore(string? itemKey, Action<string, LogLevel>? log = null)
    {
        var results = new List<TelemetryActionResult>();
        var snapshot = SettingsService.Current.VendorTelemetrySnapshot;
        var entries = snapshot
            .Where(s => itemKey == null || string.Equals(s.ItemKey, itemKey, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (entries.Count == 0)
        {
            results.Add(new(itemKey ?? "(all)", itemKey ?? "(all)", false, "No snapshot to restore from."));
            return results;
        }

        foreach (var entry in entries)
        {
            try
            {
                (bool ok, string message) = string.Equals(entry.Kind, "Service", StringComparison.OrdinalIgnoreCase)
                    ? RestoreService(entry)
                    : SetTaskEnabled(entry.Name, entry.PriorEnabled);

                results.Add(new(entry.ItemKey, entry.Name, ok, message));
                log?.Invoke(ok
                    ? $"Telemetry restored: {entry.Name} — {message}"
                    : $"Telemetry restore failed: {entry.Name} — {message}", ok ? LogLevel.Info : LogLevel.Warning);
            }
            catch (Exception ex)
            {
                results.Add(new(entry.ItemKey, entry.Name, false, ex.Message));
            }
        }

        if (itemKey == null)
        {
            SettingsService.Update(s => s.VendorTelemetrySnapshot = new List<TelemetrySnapshotEntry>());
        }
        else
        {
            SettingsService.Update(s => s.VendorTelemetrySnapshot.RemoveAll(
                e => string.Equals(e.ItemKey, itemKey, StringComparison.OrdinalIgnoreCase)));
        }
        return results;
    }

    public static bool HasSnapshot => SettingsService.Current.VendorTelemetrySnapshot.Count > 0;

    private static void CaptureSnapshotIfAbsent(IReadOnlyList<TelemetryInventoryItem> selected)
    {
        // Original-only semantics: an existing snapshot is never refreshed by a
        // later apply; it is consumed only by Restore.
        if (SettingsService.Current.VendorTelemetrySnapshot.Count > 0) return;

        var fresh = new List<TelemetrySnapshotEntry>();
        foreach (var item in selected)
        {
            fresh.Add(item.Kind == TelemetryItemKind.Service
                ? new TelemetrySnapshotEntry
                {
                    ItemKey = item.Key,
                    Kind = "Service",
                    Name = item.Name,
                    PriorStartType = item.StartTypeOrEnabled,
                    PriorWasRunning = string.Equals(item.StateText, "Running", StringComparison.OrdinalIgnoreCase),
                }
                : new TelemetrySnapshotEntry
                {
                    ItemKey = item.Key,
                    Kind = "Task",
                    Name = item.Name,
                    PriorEnabled = string.Equals(item.StartTypeOrEnabled, "Enabled", StringComparison.OrdinalIgnoreCase),
                });
        }

        SettingsService.Update(s => s.VendorTelemetrySnapshot = fresh);
    }

    private static (bool Ok, string Message) DisableService(string serviceName)
    {
        var stop = RunCapture("sc.exe", $"stop \"{serviceName}\"");
        var config = RunCapture("sc.exe", $"config \"{serviceName}\" start= disabled");
        if (config.ExitCode != 0)
        {
            return (false, $"sc config failed ({config.ExitCode}): {FirstLine(config.Output)}");
        }
        return (true, stop.ExitCode == 0 ? "Stopped and set to Disabled." : "Set to Disabled (stop reported no running instance).");
    }

    private static (bool Ok, string Message) RestoreService(TelemetrySnapshotEntry entry)
    {
        string startArg = entry.PriorStartType switch
        {
            "Automatic" => "auto",
            "Boot" => "boot",
            "System" => "system",
            "Disabled" => "disabled",
            _ => "demand",
        };
        var config = RunCapture("sc.exe", $"config \"{entry.Name}\" start= {startArg}");
        if (config.ExitCode != 0)
        {
            return (false, $"sc config failed ({config.ExitCode}): {FirstLine(config.Output)}");
        }
        if (entry.PriorWasRunning)
        {
            var start = RunCapture("sc.exe", $"start \"{entry.Name}\"");
            if (start.ExitCode != 0)
            {
                return (true, $"Start type restored; service start needs attention ({FirstLine(start.Output)}).");
            }
        }
        return (true, $"Restored start type {entry.PriorStartType}.");
    }

    private static (bool Ok, string Message) SetTaskEnabled(string taskPath, bool enabled)
    {
        string verb = enabled ? "/Enable" : "/Disable";
        var run = RunCapture("schtasks.exe", $"/Change /TN \"{taskPath}\" {verb}");
        return run.ExitCode == 0
            ? (true, enabled ? "Task enabled." : "Task disabled.")
            : (false, $"schtasks failed ({run.ExitCode}): {FirstLine(run.Output)}");
    }

    private sealed record TaskRow(string FullName, string Name, string Status, bool Enabled, string RunCommand);

    private static IReadOnlyList<TaskRow> ReadScheduledTasks()
    {
        var rows = new List<TaskRow>();
        try
        {
            var run = RunCapture("schtasks.exe", "/Query /FO LIST /V");
            if (run.ExitCode != 0) return rows;

            string? folder = null, taskFolder = null, name = null, state = null, status = null, command = null;
            void Flush()
            {
                if (string.IsNullOrEmpty(name)) return;
                // schtasks /V already prints the full path in TaskName; only join
                // when it is a bare leaf name.
                string full = name.StartsWith("\\", StringComparison.Ordinal) ? name
                    : string.IsNullOrEmpty(taskFolder) || taskFolder == "\\" ? $@"\{name}" : $@"{taskFolder}\{name}";
                rows.Add(new TaskRow(full, name, status ?? string.Empty,
                    string.Equals(state, "Enabled", StringComparison.OrdinalIgnoreCase), command ?? string.Empty));
            }

            foreach (string raw in run.Output.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.StartsWith("Folder:", StringComparison.OrdinalIgnoreCase)) folder = line[7..].Trim();
                else if (line.StartsWith("TaskName:", StringComparison.OrdinalIgnoreCase)) { Flush(); taskFolder = folder; name = line[9..].Trim(); state = null; status = null; command = null; }
                else if (line.StartsWith("Status:", StringComparison.OrdinalIgnoreCase)) status = line[7..].Trim();
                else if (line.StartsWith("Scheduled Task State:", StringComparison.OrdinalIgnoreCase)) state = line[22..].Trim();
                else if (line.StartsWith("Task To Run:", StringComparison.OrdinalIgnoreCase)) command = line[12..].Trim();
            }
            Flush();
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] Scheduled-task inventory failed: {ex.Message}");
        }
        return rows;
    }

    private static string? MapStartMode(string? startMode) => startMode switch
    {
        "Auto" => "Automatic",
        "Manual" => "Manual",
        "Disabled" => "Disabled",
        "Boot" => "Boot",
        "System" => "System",
        _ => null,
    };

    private static string ReadStartType(string serviceName)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}");
            if (key?.GetValue("Start") is int start)
            {
                return start switch { 0 => "Boot", 1 => "System", 2 => "Automatic", 3 => "Manual", 4 => "Disabled", _ => "Unknown" };
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] Start-type read skipped for {serviceName}: {ex.Message}");
        }
        return "Unknown";
    }

    private static string ReadImagePath(string serviceName)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}");
            if (key?.GetValue("ImagePath") is string raw)
            {
                return Environment.ExpandEnvironmentVariables(raw);
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] ImagePath read skipped for {serviceName}: {ex.Message}");
        }
        return string.Empty;
    }

    private static string GuessVendor(string name, string display)
    {
        string both = $"{name} {display}";
        foreach (string vendor in new[] { "Intel", "NVIDIA", "AMD", "Microsoft" })
        {
            if (both.Contains(vendor, StringComparison.OrdinalIgnoreCase)) return vendor;
        }
        return "Other";
    }

    internal static string FirstLine(string output) =>
        output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? string.Empty;

    internal static (int ExitCode, string Output) RunCapture(string exe, string arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var proc = Process.Start(psi);
        if (proc == null) return (-1, "Process did not start.");

        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();
        if (!proc.WaitForExit(TimeSpan.FromSeconds(ScQueryTimeoutSeconds)))
        {
            try { proc.Kill(entireProcessTree: true); } catch { /* already gone */ }
            proc.WaitForExit(2000);
            return (-1, "Timed out: " + stdoutTask.GetAwaiter().GetResult());
        }
        string stdout = stdoutTask.GetAwaiter().GetResult();
        string stderr = stderrTask.GetAwaiter().GetResult();
        return (proc.ExitCode, string.IsNullOrWhiteSpace(stderr) ? stdout : stdout + "\n" + stderr);
    }
}
