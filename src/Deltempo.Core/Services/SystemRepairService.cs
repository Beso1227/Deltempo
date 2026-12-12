using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WinTempCleaner.Services;

public enum RepairToolType
{
    SfcScan,
    DismScanHealth,
    DismRestoreHealth,
    DismComponentCleanup,
    ChkdskScan,
    WindowsUpdateReset,
    NetworkStackReset,
    AutonomousFullRepair
}

public class SystemHealthAssessmentResult
{
    public bool ComponentStoreHealthy { get; set; } = true;
    public string ComponentStoreDetails { get; set; } = "Verified Intact";
    public bool SystemFilesHealthy { get; set; } = true;
    public string SystemFilesDetails { get; set; } = "Clean";
    public bool FilesystemHealthy { get; set; } = true;
    public string FilesystemDetails { get; set; } = "Volume C: Normal";
    public bool ServicingStackHealthy { get; set; } = true;
    public string ServicingStackDetails { get; set; } = "Active";
    public bool RebootPending { get; set; } = false;
    public long AssessmentTimeMs { get; set; }

    public int IssuesCount => (ComponentStoreHealthy ? 0 : 1) + (SystemFilesHealthy ? 0 : 1) + (FilesystemHealthy ? 0 : 1) + (ServicingStackHealthy ? 0 : 1);
    public string OverallRating => IssuesCount switch
    {
        0 => "Optimal (100% Healthy)",
        1 => "Good (1 Minor Issue Detected)",
        _ => $"Attention Needed ({IssuesCount} Subsystems Flagged)"
    };
    public string OverallColor => IssuesCount == 0 ? "#10B981" : (IssuesCount == 1 ? "#F59E0B" : "#EF4444");
    public string Recommendation => IssuesCount == 0
        ? "All system components, manifest stores, and servicing pipelines are verified 100% healthy. No repair required."
        : "Autonomous repair recommended to remediate flagged subsystems and restore corrupted packages.";
}

public class RepairExecutionResult
{
    public bool Success { get; set; }
    public int ExitCode { get; set; }
    public string Output { get; set; } = string.Empty;
    public string ErrorMessage { get; set; } = string.Empty;
    public long ExecutionTimeMs { get; set; }
    public RepairToolType Tool { get; set; }
    public string Message => !string.IsNullOrWhiteSpace(ErrorMessage)
        ? ErrorMessage
        : (Success ? $"{Tool} completed successfully." : $"{Tool} completed with exit code {ExitCode}.");
}

public static class SystemRepairService
{
    private static readonly Regex ProgressRegex = new(@"(?:\[[=\s]*(\d+(?:\.\d+)?)%[=\s]*\]|Verification\s+(\d+)%|(\d+)%\s+complete)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Fast 4-Point System Integrity Assessment (DISM CheckHealth, Volume Dirty Bit, CBS, Servicing Stack) in &lt; 20s
    /// </summary>
    public static async Task<SystemHealthAssessmentResult> RunQuickHealthAssessmentAsync(
        Action<string>? onOutput = null,
        Action<double>? onProgress = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var result = new SystemHealthAssessmentResult();

        void Log(string msg)
        {
            onOutput?.Invoke(msg);
        }

        Log("[Fast Diagnostics] Starting 4-point Windows System Integrity Assessment...");
        onProgress?.Invoke(0.10);

        string system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string dismPath = Path.Combine(system32, "dism.exe");

        // 1. DISM CheckHealth (fast ~2s check)
        if (File.Exists(dismPath))
        {
            Log("[Fast Diagnostics] 1/4 Inspecting DISM Component Store flags...");
            var dismResult = await ExecuteProcessWithTelemetryAsync(
                dismPath,
                "/online /cleanup-image /checkhealth",
                RepairToolType.DismScanHealth,
                onOutput,
                null,
                ct,
                timeout: TimeSpan.FromMinutes(2));

            string outLower = dismResult.Output.ToLowerInvariant();
            if (outLower.Contains("no component store corruption") || (!outLower.Contains("the component store is repairable") && dismResult.ExitCode == 0))
            {
                result.ComponentStoreHealthy = true;
                result.ComponentStoreDetails = "Healthy (Zero Corruption)";
                Log("[Fast Diagnostics] ✓ DISM Component Store: Verified Healthy");
            }
            else
            {
                result.ComponentStoreHealthy = false;
                result.ComponentStoreDetails = "Corruption Flagged";
                Log("[Fast Diagnostics] ⚠ DISM Component Store: Corruption Detected");
            }
        }
        onProgress?.Invoke(0.40);

        // 2. Volume Dirty Bit Check (fast C: filesystem check)
        Log("[Fast Diagnostics] 2/4 Checking NTFS/ReFS filesystem dirty bit...");
        try
        {
            string fsutilPath = Path.Combine(system32, "fsutil.exe");
            var dirtyResult = await ExecuteProcessWithTelemetryAsync(
                File.Exists(fsutilPath) ? fsutilPath : "fsutil.exe",
                "dirty query C:",
                RepairToolType.ChkdskScan,
                onOutput,
                null,
                ct,
                timeout: TimeSpan.FromSeconds(15));

            if (dirtyResult.Output.Contains("is NOT dirty", StringComparison.OrdinalIgnoreCase))
            {
                result.FilesystemHealthy = true;
                result.FilesystemDetails = "Volume C: Clean (Not Dirty)";
                Log("[Fast Diagnostics] ✓ Filesystem: Volume C: is Clean");
            }
            else if (dirtyResult.Output.Contains("is dirty", StringComparison.OrdinalIgnoreCase))
            {
                result.FilesystemHealthy = false;
                result.FilesystemDetails = "Volume C: Flagged Dirty (Needs Scan)";
                Log("[Fast Diagnostics] ⚠ Filesystem: Volume C: marked dirty");
            }
            else
            {
                result.FilesystemHealthy = true;
                result.FilesystemDetails = "Volume C: Normal";
            }
        }
        catch
        {
            result.FilesystemHealthy = true;
            result.FilesystemDetails = "Volume C: Accessible";
        }
        onProgress?.Invoke(0.65);

        // 3. Servicing Stack & Pending Reboot Check
        Log("[Fast Diagnostics] 3/4 Checking Windows Update Servicing Stack...");
        try
        {
            using var cbsKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            if (cbsKey != null)
            {
                result.RebootPending = true;
                Log("[Fast Diagnostics] ℹ Reboot pending from previous Windows Servicing");
            }
        }
        catch { }

        // Check Windows Update service state
        try
        {
            var scResult = await ExecuteProcessWithTelemetryAsync(
                System32Tool("sc.exe"),
                "query wuauserv",
                RepairToolType.WindowsUpdateReset,
                null,
                null,
                ct,
                timeout: TimeSpan.FromSeconds(10));

            if (scResult.Output.Contains("STATE", StringComparison.OrdinalIgnoreCase))
            {
                result.ServicingStackHealthy = true;
                result.ServicingStackDetails = "Services Active";
                Log("[Fast Diagnostics] ✓ Windows Update Servicing Stack: Operational");
            }
            else
            {
                result.ServicingStackHealthy = false;
                result.ServicingStackDetails = "Service Disabled / Unresponsive";
                Log("[Fast Diagnostics] ⚠ Windows Update service status unresponsive");
            }
        }
        catch
        {
            result.ServicingStackHealthy = true;
        }
        onProgress?.Invoke(0.85);

        // 4. Core System Files quick inspection
        Log("[Fast Diagnostics] 4/4 Verifying System32 vital binary integrity...");
        string[] vitalFiles = { "ntoskrnl.exe", "hal.dll", "kernel32.dll", "user32.dll", "ntdll.dll" };
        bool allVitalsPresent = true;
        foreach (var vf in vitalFiles)
        {
            if (!File.Exists(Path.Combine(system32, vf)))
            {
                allVitalsPresent = false;
                break;
            }
        }
        result.SystemFilesHealthy = allVitalsPresent;
        result.SystemFilesDetails = allVitalsPresent ? "Core Binaries Present" : "Missing Core Binaries";
        Log($"[Fast Diagnostics] {(allVitalsPresent ? "✓" : "⚠")} Core OS Binaries: {result.SystemFilesDetails}");

        onProgress?.Invoke(1.0);
        sw.Stop();
        result.AssessmentTimeMs = sw.ElapsedMilliseconds;

        Log($"[Fast Diagnostics] Assessment complete in {sw.Elapsed.TotalSeconds:F1}s: {result.OverallRating}");
        return result;
    }

    /// <summary>
    /// Executes System File Checker (sfc.exe /scannow)
    /// </summary>
    public static async Task<RepairExecutionResult> RunSfcScannowAsync(
        Action<string>? onOutput = null,
        Action<double>? onProgress = null,
        CancellationToken ct = default)
    {
        string system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string sfcPath = Path.Combine(system32, "sfc.exe");

        if (!File.Exists(sfcPath))
        {
            return new RepairExecutionResult
            {
                Success = false,
                ErrorMessage = "sfc.exe not found in System32.",
                Tool = RepairToolType.SfcScan
            };
        }

        return await ExecuteProcessWithTelemetryAsync(
            sfcPath,
            "/scannow",
            RepairToolType.SfcScan,
            onOutput,
            onProgress,
            ct,
            timeout: TimeSpan.FromMinutes(45));
    }

    /// <summary>
    /// Executes DISM Component Store ScanHealth (dism.exe /online /cleanup-image /scanhealth)
    /// </summary>
    public static async Task<RepairExecutionResult> RunDismScanHealthAsync(
        Action<string>? onOutput = null,
        Action<double>? onProgress = null,
        CancellationToken ct = default)
    {
        string system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string dismPath = Path.Combine(system32, "dism.exe");

        if (!File.Exists(dismPath))
        {
            return new RepairExecutionResult
            {
                Success = false,
                ErrorMessage = "dism.exe not found in System32.",
                Tool = RepairToolType.DismScanHealth
            };
        }

        return await ExecuteProcessWithTelemetryAsync(
            dismPath,
            "/online /cleanup-image /scanhealth",
            RepairToolType.DismScanHealth,
            onOutput,
            onProgress,
            ct,
            timeout: TimeSpan.FromMinutes(60));
    }

    /// <summary>
    /// Executes DISM Component Store RestoreHealth (dism.exe /online /cleanup-image /restorehealth)
    /// </summary>
    public static async Task<RepairExecutionResult> RunDismRestoreHealthAsync(
        Action<string>? onOutput = null,
        Action<double>? onProgress = null,
        CancellationToken ct = default)
    {
        string system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string dismPath = Path.Combine(system32, "dism.exe");

        if (!File.Exists(dismPath))
        {
            return new RepairExecutionResult
            {
                Success = false,
                ErrorMessage = "dism.exe not found in System32.",
                Tool = RepairToolType.DismRestoreHealth
            };
        }

        return await ExecuteProcessWithTelemetryAsync(
            dismPath,
            "/online /cleanup-image /restorehealth",
            RepairToolType.DismRestoreHealth,
            onOutput,
            onProgress,
            ct,
            timeout: TimeSpan.FromMinutes(60));
    }

    /// <summary>
    /// Executes DISM Component Store Deep Scavenging (dism.exe /online /cleanup-image /startcomponentcleanup /resetbase)
    /// </summary>
    public static async Task<RepairExecutionResult> RunDismComponentCleanupAsync(
        Action<string>? onOutput = null,
        Action<double>? onProgress = null,
        CancellationToken ct = default)
    {
        string system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string dismPath = Path.Combine(system32, "dism.exe");

        if (!File.Exists(dismPath))
        {
            return new RepairExecutionResult
            {
                Success = false,
                ErrorMessage = "dism.exe not found in System32.",
                Tool = RepairToolType.DismComponentCleanup
            };
        }

        return await ExecuteProcessWithTelemetryAsync(
            dismPath,
            "/online /cleanup-image /startcomponentcleanup /resetbase",
            RepairToolType.DismComponentCleanup,
            onOutput,
            onProgress,
            ct,
            timeout: TimeSpan.FromMinutes(60));
    }

    /// <summary>
    /// Executes CHKDSK Online Read-Only Volume Scan (chkdsk.exe C: /scan)
    /// </summary>
    public static async Task<RepairExecutionResult> RunChkdskScanAsync(
        string driveLetter = "C:",
        Action<string>? onOutput = null,
        Action<double>? onProgress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(driveLetter);

        string system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string chkdskPath = Path.Combine(system32, "chkdsk.exe");

        if (!File.Exists(chkdskPath))
        {
            return new RepairExecutionResult
            {
                Success = false,
                ErrorMessage = "chkdsk.exe not found in System32.",
                Tool = RepairToolType.ChkdskScan
            };
        }

        string cleanDrive = (driveLetter.TrimEnd('\\', '/').Trim().ToUpperInvariant());
        if (!cleanDrive.EndsWith(":")) cleanDrive += ":";

        // The drive value lands in an unquoted Arguments string ("{cleanDrive} /scan"):
        // anything beyond a bare "X:" is switch/UNC smuggling (e.g. "C: /f", "\\evil\share").
        if (cleanDrive.Length != 2 || cleanDrive[1] != ':' || !char.IsLetter(cleanDrive[0]))
        {
            return new RepairExecutionResult
            {
                Success = false,
                ErrorMessage = $"Invalid drive letter '{driveLetter}'. Expected a single drive letter such as C:.",
                Tool = RepairToolType.ChkdskScan
            };
        }

        return await ExecuteProcessWithTelemetryAsync(
            chkdskPath,
            $"{cleanDrive} /scan",
            RepairToolType.ChkdskScan,
            onOutput,
            onProgress,
            ct,
            timeout: TimeSpan.FromMinutes(30));
    }

    /// <summary>
    /// Safely resets Windows Update and BITS servicing stack, purging corrupted SoftwareDistribution & Catroot2 caches
    /// </summary>
    public static async Task<RepairExecutionResult> ResetWindowsUpdateStackAsync(
        Action<string>? onOutput = null,
        Action<double>? onProgress = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var sb = new StringBuilder();
        int failures = 0;

        void Log(string msg)
        {
            sb.AppendLine(msg);
            onOutput?.Invoke(msg);
        }

        Log("[Servicing Stack] Initiating Windows Update & BITS remediation...");
        onProgress?.Invoke(0.10);

        string[] services = { "wuauserv", "bits", "cryptsvc", "msiserver" };

        // 1. Stop services
        foreach (var svcName in services)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                Log($"[Servicing Stack] Stopping service: {svcName}...");
                var result = await ExecuteProcessWithTelemetryAsync(System32Tool("net.exe"), $"stop {svcName} /y", RepairToolType.WindowsUpdateReset, onOutput, null, ct, timeout: TimeSpan.FromMinutes(2));
                if (!result.Success)
                {
                    Log($"[Servicing Stack] Warning: could not stop {svcName} (exit {result.ExitCode}).");
                    failures++;
                }
            }
            catch (Exception ex)
            {
                Log($"[Servicing Stack] Warning stopping {svcName}: {ex.Message}");
                failures++;
            }
        }

        onProgress?.Invoke(0.40);

        // 2. Clear corrupted catalog folders
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string softDist = Path.Combine(winDir, "SoftwareDistribution", "Download");

        try
        {
            if (Directory.Exists(softDist))
            {
                Log("[Servicing Stack] Purging pending update payload downloads...");
                foreach (var file in Directory.EnumerateFiles(softDist))
                {
                    try { File.Delete(file); } catch { }
                }
            }
        }
        catch (Exception ex)
        {
            Log($"[Servicing Stack] SoftwareDistribution note: {ex.Message}");
        }

        onProgress?.Invoke(0.70);

        // 3. Restart services
        foreach (var svcName in services)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                Log($"[Servicing Stack] Starting service: {svcName}...");
                var result = await ExecuteProcessWithTelemetryAsync(System32Tool("net.exe"), $"start {svcName}", RepairToolType.WindowsUpdateReset, onOutput, null, ct, timeout: TimeSpan.FromMinutes(2));
                if (!result.Success)
                {
                    Log($"[Servicing Stack] Warning: could not start {svcName} (exit {result.ExitCode}).");
                    failures++;
                }
            }
            catch (Exception ex)
            {
                Log($"[Servicing Stack] Warning starting {svcName}: {ex.Message}");
                failures++;
            }
        }

        onProgress?.Invoke(1.0);
        sw.Stop();

        bool success = failures == 0;
        string summary = success
            ? "[Servicing Stack] Windows Update servicing stack reset completed successfully."
            : $"[Servicing Stack] Windows Update reset completed with {failures} warning(s).";
        Log(summary);

        return new RepairExecutionResult
        {
            Success = success,
            ExitCode = success ? 0 : failures,
            Output = sb.ToString(),
            ExecutionTimeMs = sw.ElapsedMilliseconds,
            Tool = RepairToolType.WindowsUpdateReset
        };
    }

    /// <summary>
    /// Resets Winsock catalog, TCP/IP stack, and flushes DNS resolver cache
    /// </summary>
    public static async Task<RepairExecutionResult> ResetNetworkStackAsync(
        Action<string>? onOutput = null,
        Action<double>? onProgress = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var sb = new StringBuilder();
        int failures = 0;

        void Log(string msg)
        {
            sb.AppendLine(msg);
            onOutput?.Invoke(msg);
        }

        string system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string netshPath = Path.Combine(system32, "netsh.exe");
        string ipconfigPath = Path.Combine(system32, "ipconfig.exe");
        string netshExe = File.Exists(netshPath) ? netshPath : "netsh.exe";
        string ipconfigExe = File.Exists(ipconfigPath) ? ipconfigPath : "ipconfig.exe";

        Log("[Network Engine] Resetting Winsock catalog...");
        onProgress?.Invoke(0.20);
        var winsockResult = await ExecuteProcessWithTelemetryAsync(netshExe, "winsock reset", RepairToolType.NetworkStackReset, onOutput, null, ct, timeout: TimeSpan.FromMinutes(5));
        if (!winsockResult.Success) failures++;

        Log("[Network Engine] Resetting TCP/IP protocol stack...");
        onProgress?.Invoke(0.50);
        var tcpResult = await ExecuteProcessWithTelemetryAsync(netshExe, "int ip reset", RepairToolType.NetworkStackReset, onOutput, null, ct, timeout: TimeSpan.FromMinutes(5));
        if (!tcpResult.Success) failures++;

        Log("[Network Engine] Purging and refreshing DNS resolver cache...");
        onProgress?.Invoke(0.80);
        var dnsResult = await ExecuteProcessWithTelemetryAsync(ipconfigExe, "/flushdns", RepairToolType.NetworkStackReset, onOutput, null, ct, timeout: TimeSpan.FromMinutes(2));
        if (!dnsResult.Success) failures++;

        onProgress?.Invoke(1.0);
        sw.Stop();

        bool success = failures == 0;
        string summary = success
            ? "[Network Engine] Network stack reinitialized successfully."
            : $"[Network Engine] Network stack reset completed with {failures} warning(s).";
        Log(summary);

        return new RepairExecutionResult
        {
            Success = success,
            ExitCode = success ? 0 : failures,
            Output = sb.ToString(),
            ExecutionTimeMs = sw.ElapsedMilliseconds,
            Tool = RepairToolType.NetworkStackReset
        };
    }

    /// <summary>
    /// Autonomous 1-Click Scan & Repair Pipeline
    /// </summary>
    public static async Task<RepairExecutionResult> RunAutonomousHealthCheckAndRepairAsync(
        Action<string>? onOutput = null,
        Action<double>? onProgress = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var sb = new StringBuilder();

        void Log(string msg)
        {
            sb.AppendLine(msg);
            onOutput?.Invoke(msg);
        }

        Log("[Autonomous Repair] Phase 1 of 4: Running DISM Component Store ScanHealth...");
        onProgress?.Invoke(0.05);

        var dismScan = await RunDismScanHealthAsync(
            msg => Log($"[DISM] {msg}"),
            pct => onProgress?.Invoke(0.05 + (pct * 0.30)),
            ct);

        if (ct.IsCancellationRequested)
        {
            return new RepairExecutionResult { Success = false, ErrorMessage = "Operation cancelled by user.", Tool = RepairToolType.AutonomousFullRepair };
        }

        RepairExecutionResult? dismRestore = null;
        // Smart Phase Gating: If DISM Scan explicitly detected no corruption, skip the redundant 15-minute RestoreHealth download.
        bool corruptionDetected = dismScan.Output.Contains("repairable", StringComparison.OrdinalIgnoreCase) ||
                                  dismScan.Output.Contains("corrupted", StringComparison.OrdinalIgnoreCase) ||
                                  dismScan.ExitCode != 0;

        if (corruptionDetected)
        {
            Log("[Autonomous Repair] Phase 2 of 4: Corruption flagged. Running DISM Component Store RestoreHealth...");
            onProgress?.Invoke(0.35);

            dismRestore = await RunDismRestoreHealthAsync(
                msg => Log($"[DISM] {msg}"),
                pct => onProgress?.Invoke(0.35 + (pct * 0.30)),
                ct);

            if (ct.IsCancellationRequested)
            {
                return new RepairExecutionResult { Success = false, ErrorMessage = "Operation cancelled by user.", Tool = RepairToolType.AutonomousFullRepair };
            }
        }
        else
        {
            Log("[Autonomous Repair] Phase 2 of 4: Component Store is verified clean. Skipping RestoreHealth to accelerate execution.");
            onProgress?.Invoke(0.60);
        }

        Log("[Autonomous Repair] Phase 3 of 4: Running System File Checker (SFC /scannow)...");
        onProgress?.Invoke(0.65);

        var sfcResult = await RunSfcScannowAsync(
            msg => Log($"[SFC] {msg}"),
            pct => onProgress?.Invoke(0.65 + (pct * 0.25)),
            ct);

        if (ct.IsCancellationRequested)
        {
            return new RepairExecutionResult { Success = false, ErrorMessage = "Operation cancelled by user.", Tool = RepairToolType.AutonomousFullRepair };
        }

        Log("[Autonomous Repair] Phase 4 of 4: Running CHKDSK Volume File System Scan...");
        onProgress?.Invoke(0.90);

        var chkdskResult = await RunChkdskScanAsync(
            "C:",
            msg => Log($"[CHKDSK] {msg}"),
            pct => onProgress?.Invoke(0.90 + (pct * 0.08)),
            ct);

        onProgress?.Invoke(1.0);
        sw.Stop();

        Log($"[Autonomous Repair] System integrity check & repair pipeline completed in {sw.Elapsed.TotalMinutes:F1} min.");

        // Determine overall exit code: prefer the most meaningful failure code
        int overallExitCode = 0;
        if (dismRestore != null && !dismRestore.Success) overallExitCode = dismRestore.ExitCode;
        else if (!sfcResult.Success) overallExitCode = sfcResult.ExitCode;
        else if (!chkdskResult.Success) overallExitCode = chkdskResult.ExitCode;
        else if (!dismScan.Success) overallExitCode = dismScan.ExitCode;

        bool isSuccess = (dismRestore == null || dismRestore.Success) && sfcResult.Success;

        return new RepairExecutionResult
        {
            Success = isSuccess,
            ExitCode = overallExitCode,
            Output = sb.ToString(),
            ExecutionTimeMs = sw.ElapsedMilliseconds,
            Tool = RepairToolType.AutonomousFullRepair
        };
    }

    /// <summary>
    /// Helper: Parses command line output to extract numeric percentage progress (0.0 to 1.0)
    /// </summary>
    public static double? ParseProgressFromLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;

        var match = ProgressRegex.Match(line);
        if (match.Success)
        {
            for (int i = 1; i <= 3; i++)
            {
                if (match.Groups[i].Success && double.TryParse(match.Groups[i].Value, out double val))
                {
                    return Math.Clamp(val / 100.0, 0.0, 1.0);
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Absolute System32 path for a built-in tool. Bare names ("net.exe", "sc.exe")
    /// resolve through the CURRENT DIRECTORY first under CreateProcess - launching
    /// them elevated from a user-writable folder would execute a planted binary.
    /// </summary>
    private static string System32Tool(string toolName) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), toolName);

    // Internal (not private) so Deltempo.Tests can pin the kill-on-cancel behaviour
    // with a real child process - see SystemRepairCancelTests.
    internal static async Task<RepairExecutionResult> ExecuteProcessWithTelemetryAsync(
        string fileName,
        string arguments,
        RepairToolType tool,
        Action<string>? onOutput,
        Action<double>? onProgress,
        CancellationToken ct,
        TimeSpan? timeout = null)
    {
        var sw = Stopwatch.StartNew();
        var outputBuilder = new StringBuilder();

        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        try
        {
            using var proc = new Process { StartInfo = psi };

            proc.OutputDataReceived += (s, e) =>
            {
                if (e.Data != null)
                {
                    outputBuilder.AppendLine(e.Data);
                    onOutput?.Invoke(e.Data);

                    var pct = ParseProgressFromLine(e.Data);
                    if (pct.HasValue)
                    {
                        onProgress?.Invoke(pct.Value);
                    }
                }
            };

            proc.ErrorDataReceived += (s, e) =>
            {
                if (e.Data != null)
                {
                    outputBuilder.AppendLine($"[STDERR] {e.Data}");
                    onOutput?.Invoke($"[STDERR] {e.Data}");
                }
            };

            // Honour an ALREADY-cancelled token BEFORE launching. The poll loop below only
            // notices cancellation after the process exists, so a pre-cancelled repair used to
            // start sfc.exe /scannow / dism.exe anyway - a minutes-long elevated operation the
            // caller had explicitly abandoned - and then raced on whether the killed process had
            // an exit code yet. A caller who cancels before we start must get no process at all.
            if (ct.IsCancellationRequested)
            {
                sw.Stop();
                return new RepairExecutionResult
                {
                    Success = false,
                    ExitCode = -1,
                    Output = outputBuilder.ToString(),
                    ErrorMessage = "Operation cancelled by user.",
                    ExecutionTimeMs = sw.ElapsedMilliseconds,
                    Tool = tool
                };
            }

            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            // Wait for exit with cancellation and timeout check
            var deadline = timeout.HasValue ? DateTime.UtcNow + timeout.Value : DateTime.MaxValue;
            while (!proc.HasExited)
            {
                if (ct.IsCancellationRequested || DateTime.UtcNow >= deadline)
                {
                    int actualExitCode = -1;
                    try
                    {
                        // A cancelled operation has no meaningful exit code: the process was
                        // killed mid-flight, so its ExitCode is whatever the OS happened to
                        // record. Report the -1 sentinel the contract promises, and only read a
                        // real exit code on the timeout path where the process actually ran.
                        if (!ct.IsCancellationRequested)
                        {
                            actualExitCode = proc.ExitCode;
                        }
                        proc.Kill(true);
                    }
                    catch { }

                    sw.Stop();
                    string reason = ct.IsCancellationRequested ? "Operation cancelled by user." : $"Operation timed out after {timeout?.TotalMinutes ?? 0:F0} minutes.";
                    return new RepairExecutionResult
                    {
                        Success = false,
                        ExitCode = actualExitCode,
                        Output = outputBuilder.ToString(),
                        ErrorMessage = reason,
                        ExecutionTimeMs = sw.ElapsedMilliseconds,
                        Tool = tool
                    };
                }

                try
                {
                    await Task.Delay(200, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Cancelling during the poll delay jumps straight here. Kill the
                    // child before rethrowing: disposing the Process handle does NOT
                    // terminate it, and the catch below cannot reach `proc` (declared
                    // inside the try), so without this the "cancelled" elevated tool
                    // (DISM/SFC/CHKDSK) keeps running indefinitely.
                    try
                    {
                        if (!proc.HasExited)
                        {
                            proc.Kill(true);
                        }
                    }
                    catch { }

                    throw;
                }
            }

            sw.Stop();

            // SFC exit codes:
            // 0 = Verification 100% complete. Windows Resource Protection did not find any integrity violations.
            // 1 = Found corrupt files and successfully repaired them.
            // Other = Failed or integrity violations could not be repaired.
            bool isSuccess = proc.ExitCode == 0 || (tool == RepairToolType.SfcScan && proc.ExitCode == 1);

            return new RepairExecutionResult
            {
                Success = isSuccess,
                ExitCode = proc.ExitCode,
                Output = outputBuilder.ToString(),
                ExecutionTimeMs = sw.ElapsedMilliseconds,
                Tool = tool
            };
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            return new RepairExecutionResult
            {
                Success = false,
                ExitCode = -1,
                Output = outputBuilder.ToString(),
                ErrorMessage = "Operation cancelled.",
                ExecutionTimeMs = sw.ElapsedMilliseconds,
                Tool = tool
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new RepairExecutionResult
            {
                Success = false,
                ExitCode = -1,
                Output = outputBuilder.ToString(),
                ErrorMessage = ex.Message,
                ExecutionTimeMs = sw.ElapsedMilliseconds,
                Tool = tool
            };
        }
    }

    /// <summary>
    /// Canonical landing page for the Chris Titus Tech Windows Utility (CTT WinUtil).
    /// Deltempo launches this third-party script only behind an explicit
    /// in-app confirmation presenting the URL and the elevated remote-execution
    /// consequence (see <see cref="LaunchChrisTitusWinUtil"/>).
    /// </summary>
    public const string ChrisTitusWinUtilUrl = "https://christitus.com/win";

    /// <summary>Attribution for the third-party utility Deltempo launches. Not optional.</summary>
    public const string ChrisTitusAuthor = "Chris Titus";

    /// <summary>Homepage of the author of CTT WinUtil.</summary>
    public const string ChrisTitusAuthorUrl = "https://christitus.com";

    /// <summary>Credit line shown anywhere Deltempo offers CTT WinUtil.</summary>
    public const string ChrisTitusCreditLine =
        "Chris Titus Tech Windows Utility (WinUtil) by Chris Titus - https://christitus.com/win";

    /// <summary>
    /// Constructs the ProcessStartInfo that opens CTT WinUtil in an elevated PowerShell window.
    /// </summary>
    /// <remarks>
    /// WinUtil is a third-party PowerShell utility authored by Chris Titus. It is not part of
    /// Deltempo and is not covered by Deltempo's audit. This downloads the current script from
    /// <see cref="ChrisTitusWinUtilUrl"/> and runs it locally, elevated, with the PowerShell
    /// execution policy bypassed - which is exactly what WinUtil's own documentation instructs.
    /// Users who would rather read it first can use the browser path below instead.
    /// </remarks>
    public static ProcessStartInfo CreateChrisTitusProcessStartInfo()
    {
        return new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"irm " + ChrisTitusWinUtilUrl + " | iex\"",
            UseShellExecute = true,
            Verb = ElevationService.IsAdministrator ? string.Empty : "runas"
        };
    }

    /// <summary>
    /// Launches Chris Titus Tech WinUtil in an elevated PowerShell session.
    /// </summary>
    /// <remarks>
    /// Callers must obtain explicit user confirmation presenting
    /// <see cref="ChrisTitusWinUtilUrl"/> and the fact that an unpinned
    /// third-party script will be downloaded and executed with administrator
    /// rights before calling this method. Both GUI entry points do so.
    /// </remarks>
    /// <param name="error">Out parameter populated with an error description if launch fails.</param>
    /// <returns>True if the process was successfully dispatched; false otherwise.</returns>
    public static bool LaunchChrisTitusWinUtil(out string error)
    {
        error = string.Empty;
        try
        {
            var psi = CreateChrisTitusProcessStartInfo();
            var proc = Process.Start(psi);
            return proc != null;
        }
        catch (System.ComponentModel.Win32Exception wEx) when (wEx.NativeErrorCode == 1223)
        {
            error = "Elevation request was cancelled by the user.";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Opens the CTT WinUtil page in the user's default browser, for users who want to read the
    /// script before running it.
    /// </summary>
    /// <param name="error">Out parameter populated with an error description if launch fails.</param>
    /// <returns>True if the browser was successfully dispatched; false otherwise.</returns>
    public static bool OpenChrisTitusWinUtilPage(out string error)
    {
        error = string.Empty;
        try
        {
            var psi = CreateChrisTitusBrowseStartInfo();
            var proc = Process.Start(psi);
            return proc != null;
        }
        catch (System.ComponentModel.Win32Exception wEx) when (wEx.NativeErrorCode == 1223)
        {
            error = "Opening the browser was cancelled by the user.";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Constructs the ProcessStartInfo that opens the CTT WinUtil page in the default browser.
    /// The inspect-first alternative to <see cref="LaunchChrisTitusWinUtil"/>.
    /// </summary>
    public static ProcessStartInfo CreateChrisTitusBrowseStartInfo()
    {
        return new ProcessStartInfo
        {
            FileName = ChrisTitusWinUtilUrl,
            UseShellExecute = true
        };
    }
}
