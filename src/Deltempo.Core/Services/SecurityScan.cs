using System.Diagnostics;
using System.IO;
using System.Management;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

public enum SecurityBucket
{
    Confirmed,
    Suspicious,
    KnownMiner
}

/// <summary>One scan finding with the evidence that produced it. Pure data.</summary>
public sealed class SecurityFinding
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public SecurityBucket Bucket { get; set; } = SecurityBucket.Suspicious;
    public string Title { get; init; } = string.Empty;
    public List<string> Evidence { get; } = new();
    public List<string> BinaryPaths { get; } = new();
    public List<int> ProcessIds { get; } = new();
    public List<string> ServiceNames { get; } = new();
    public List<string> TaskPaths { get; } = new();
    public List<(string Hive, string KeyPath, string ValueName)> RunKeyValues { get; } = new();
    public List<(string ClassName, string Name)> WmiConsumers { get; } = new();
}

/// <summary>Process snapshot fed to the pure classifier (unit-testable without a live PID).</summary>
public sealed record ProcessSnapshot(
    int Pid,
    string Name,
    string? Path,
    string? CommandLine,
    bool? IsSigned,
    string? Signer);

/// <summary>
/// Deterministic process classifier: miner-name catalogue, masquerade rules,
/// command-line pool indicators. Signed known miners land in their own bucket;
/// unsigned/temp-path miners are confirmed trojans. Pure — no I/O.
/// </summary>
public static class SecurityClassifier
{
    public static readonly string[] MinerNameStems =
    {
        "xmrig", "xmr-stak", "minergate", "nicehash", "ethminer", "phoenixminer",
        "nbminer", "teamredminer", "lolminer", "gminer", "trexminer", "srbminer",
        "cast-xmr", "ewbf", "ccminer", "bminer", "cpuminer", "wildrig", "hiveos",
        "miner", "mining",
    };

    public static readonly Dictionary<string, string> SystemImagePaths =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["svchost.exe"] = @"System32",
            ["csrss.exe"] = @"System32",
            ["smss.exe"] = @"System32",
            ["winlogon.exe"] = @"System32",
            ["wininit.exe"] = @"System32",
            ["services.exe"] = @"System32",
            ["lsass.exe"] = @"System32",
            ["conhost.exe"] = @"System32\conhost.exe",
            ["rundll32.exe"] = @"System32",
            ["dllhost.exe"] = @"System32",
            ["taskhostw.exe"] = @"System32",
            ["spoolsv.exe"] = @"System32",
            ["dwm.exe"] = @"System32",
            ["fontdrvhost.exe"] = @"System32",
            ["RuntimeBroker.exe"] = @"System32",
            ["SearchIndexer.exe"] = @"System32",
        };

    public static readonly string[] PoolHosts =
    {
        "pool.supportxmr.com", "xmr.pool.minergate.com", "stratum.f2pool.com",
        "eth.ss.poolin.com", "eu1.ethermine.org", "pool.woolypooly.com",
        "monero.poolbinance.com", "public-pool.io", "gulf.moneroocean.stream",
        "pool.minexmr.com", "xmr-us-central.soulbound.stream",
    };

    private static readonly int[] PoolPorts = { 3333, 3335, 4444, 5555, 7777, 14444, 45700 };

    public static bool IsInUserWritableDir(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string p = path.Replace('/', '\\');
        return p.Contains(@"\Temp\", StringComparison.OrdinalIgnoreCase)
            || p.Contains(@"\AppData\", StringComparison.OrdinalIgnoreCase)
            || p.Contains(@"\ProgramData\", StringComparison.OrdinalIgnoreCase)
            || p.Contains(@"\Users\Public\", StringComparison.OrdinalIgnoreCase)
            || p.Contains(@"\Downloads\", StringComparison.OrdinalIgnoreCase)
            || p.Contains(@"\Desktop\", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsMinerName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        string file = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
        return MinerNameStems.Any(stem => file.Equals(stem, StringComparison.Ordinal) || file.Contains(stem));
    }

    private static bool HasPoolIndicator(string? cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;
        string c = cmd.ToLowerInvariant();
        return c.Contains("stratum") || c.Contains("--pool") || c.Contains("-o pool")
            || PoolHosts.Any(h => c.Contains(h))
            || c.Contains("mining.pool") || c.Contains("pool.minexmr");
    }

    /// <summary>
    /// Classifies one process. Returns null for nothing-actionable + a bucket and
    /// human-readable evidence otherwise. Known pool connections attach later by
    /// the scan engine as extra evidence.
    /// </summary>
    public static (SecurityBucket Bucket, List<string> Evidence)? Classify(ProcessSnapshot p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var evidence = new List<string>();
        string name = p.Name ?? string.Empty;
        string? path = p.Path;

        // Masquerade: a system image name living outside its true home is a strong signal.
        if (SystemImagePaths.TryGetValue(Path.GetFileName(name), out string? expectedDir) &&
            !string.IsNullOrWhiteSpace(path))
        {
            string full = path.Replace('/', '\\');
            bool ok = expectedDir.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? full.EndsWith(expectedDir, StringComparison.OrdinalIgnoreCase)
                : full.Contains("\\" + expectedDir + "\\", StringComparison.OrdinalIgnoreCase)
                  // 32-bit copies legitimately live in SysWOW64.
                  || (string.Equals(expectedDir, "System32", StringComparison.OrdinalIgnoreCase) &&
                      full.Contains(@"\SysWOW64\" + Path.GetFileName(full), StringComparison.OrdinalIgnoreCase));
            if (!ok)
            {
                evidence.Add($"Masquerades as {Path.GetFileName(name)} but runs from {path} (expected Windows\\{expectedDir}).");
                return (SecurityBucket.Confirmed, evidence);
            }
        }

        bool minerName = IsMinerName(name) || IsMinerName(path);
        bool poolFlag = HasPoolIndicator(p.CommandLine);
        bool userDir = IsInUserWritableDir(path);
        bool signed = p.IsSigned == true;

        if (minerName)
        {
            evidence.Add($"Process name matches known miner catalogue ({name}).");
            if (p.IsSigned == false) evidence.Add($"Binary is unsigned ({path}).");
            if (signed) evidence.Add($"Binary is signed by {p.Signer}.");
            if (userDir) evidence.Add($"Running from a user-writable location: {path}.");
            if (poolFlag) evidence.Add("Command line contains mining-pool indicators.");

            if (signed && !userDir && !poolFlag)
            {
                return (SecurityBucket.KnownMiner, evidence);
            }
            return (SecurityBucket.Confirmed, evidence);
        }

        if (poolFlag)
        {
            evidence.Add($"Command line contains mining-pool indicators: {Trim(p.CommandLine)}");
            if (p.IsSigned == false) evidence.Add("Binary is unsigned.");
            if (userDir) evidence.Add($"Running from a user-writable location: {path}.");
            return (SecurityBucket.Suspicious, evidence);
        }

        // LOLBin from temp: rundll32/regsvr32/mshta loading a payload in a user dir.
        string lowerName = Path.GetFileName(name).ToLowerInvariant();
        if ((lowerName is "rundll32.exe" or "regsvr32.exe" or "mshta.exe") && userDir)
        {
            evidence.Add($"{name} executing from a user-writable location: {Trim(p.CommandLine)}");
            return (SecurityBucket.Suspicious, evidence);
        }

        // Encoded PowerShell is a classic fileless-persistence carrier — but the
        // signed in-box copy running an admin's own script is routine. Only flag
        // it when it is not the genuine Windows PowerShell host.
        bool genuinePowerShell = path != null &&
            path.Replace('/', '\\').Contains(@"\Windows\System32\WindowsPowerShell\", StringComparison.OrdinalIgnoreCase);
        if (!genuinePowerShell &&
            lowerName.StartsWith("powershell", StringComparison.Ordinal) &&
            p.CommandLine != null &&
            (p.CommandLine.Contains("-enc", StringComparison.OrdinalIgnoreCase) ||
             p.CommandLine.Contains("EncodedCommand", StringComparison.OrdinalIgnoreCase) ||
             p.CommandLine.Contains("DownloadString", StringComparison.OrdinalIgnoreCase) ||
             p.CommandLine.Contains("FromBase64String", StringComparison.OrdinalIgnoreCase)))
        {
            evidence.Add($"PowerShell with encoded/download cradle: {Trim(p.CommandLine)}");
            return (SecurityBucket.Suspicious, evidence);
        }

        return null;
    }

    private static string Trim(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        return s.Length > 180 ? s[..180] + "…" : s;
    }

    internal static bool IsPoolEndpoint(string ip, int port, IReadOnlySet<string> poolIps) =>
        poolIps.Contains(ip) || PoolPorts.Contains(port);
}

/// <summary>
/// Live security scan: processes (CIM + signer sampling), persistence
/// (services/tasks/Run keys/WMI consumers), and mining-pool connections.
/// On-demand only — no watcher, no residency.
/// </summary>
public static class SecurityScanService
{
    public static async Task<IReadOnlyList<SecurityFinding>> ScanAsync(
        Action<string, LogLevel>? log = null, CancellationToken ct = default)
    {
        var findings = new List<SecurityFinding>();
        var byPath = new Dictionary<string, SecurityFinding>(StringComparer.OrdinalIgnoreCase);

        SecurityFinding GetOrCreate(string pathKey, string title)
        {
            if (byPath.TryGetValue(pathKey, out var existing)) return existing;
            var f = new SecurityFinding { Title = title };
            if (!string.IsNullOrWhiteSpace(pathKey)) f.BinaryPaths.Add(pathKey);
            byPath[pathKey] = f;
            findings.Add(f);
            return f;
        }

        // Pool IPs (best effort, short timeouts): resolve catalogue hosts.
        var poolIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await Task.Run(() =>
        {
            foreach (string host in SecurityClassifier.PoolHosts)
            {
                try
                {
                    using var cts = new CancellationTokenSource(2000);
                    foreach (IPAddress ip in Dns.GetHostAddresses(host))
                    {
                        poolIps.Add(ip.ToString());
                    }
                }
                catch { /* offline / NXDOMAIN: port heuristic still applies */ }
            }
        }, ct).ConfigureAwait(false);

        var poolConnectionsByPid = new Dictionary<int, List<string>>();
        try
        {
            var (exit, output) = VendorTelemetryService.RunCapture("netstat.exe", "-ano");
            if (exit == 0)
            {
                foreach (string raw in output.Split('\n'))
                {
                    var parts = raw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 5 || parts[0] != "TCP") continue;
                    if (!parts[3].Equals("ESTABLISHED", StringComparison.OrdinalIgnoreCase)) continue;
                    string foreign = parts[2];
                    int colon = foreign.LastIndexOf(':');
                    if (colon <= 0) continue;
                    string ip = foreign[..colon].Trim('[', ']');
                    if (!int.TryParse(foreign[(colon + 1)..], out int port)) continue;
                    if (!int.TryParse(parts[4], out int pid)) continue;
                    if (SecurityClassifier.IsPoolEndpoint(ip, port, poolIps) && poolIps.Count > 0 || poolIps.Contains(ip))
                    {
                        if (!poolConnectionsByPid.TryGetValue(pid, out var list)) poolConnectionsByPid[pid] = list = new List<string>();
                        list.Add($"{ip}:{port}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] netstat scan skipped: {ex.Message}");
        }

        // --- Processes via CIM ---
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT ProcessId, Name, ExecutablePath, CommandLine, ParentProcessId FROM Win32_Process");
            foreach (ManagementObject proc in searcher.Get())
            {
                ct.ThrowIfCancellationRequested();
                int pid = Convert.ToInt32(proc["ProcessId"]);
                string name = proc["Name"]?.ToString() ?? string.Empty;
                string? path = proc["ExecutablePath"]?.ToString();
                string? cmd = proc["CommandLine"]?.ToString();

                // Signer sampling is the expensive step — only for candidates.
                bool interesting = SecurityClassifier.Classify(new ProcessSnapshot(pid, name, path, cmd, null, null)) != null
                                   || poolConnectionsByPid.ContainsKey(pid);
                bool? signed = null;
                string? signer = null;
                if (interesting && !string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    (signed, signer) = CheckSigned(path);
                }

                var verdict = SecurityClassifier.Classify(new ProcessSnapshot(pid, name, path, cmd, signed, signer));
                bool poolHit = poolConnectionsByPid.TryGetValue(pid, out var endpoints);

                if (verdict == null && !poolHit) continue;

                string title = string.IsNullOrWhiteSpace(path) ? name : Path.GetFileName(path);
                var finding = GetOrCreate(path ?? name, title);
                finding.ProcessIds.Add(pid);
                if (verdict != null)
                {
                    finding.Bucket = Escalate(finding.Bucket, verdict.Value.Evidence.Count > 0 ? verdict.Value.Bucket : SecurityBucket.Suspicious);
                    foreach (string e in verdict.Value.Evidence)
                    {
                        if (!finding.Evidence.Contains(e)) finding.Evidence.Add(e);
                    }
                }
                else
                {
                    finding.Bucket = Escalate(finding.Bucket, SecurityBucket.Suspicious);
                }
                if (poolHit)
                {
                    finding.Evidence.Add($"Connected to known mining-pool endpoint(s): {string.Join(", ", endpoints!)}.");
                    if (finding.Bucket == SecurityBucket.Suspicious && (verdict?.Bucket == SecurityBucket.Confirmed))
                    {
                        finding.Bucket = SecurityBucket.Confirmed;
                    }
                }
                if (signed == false && verdict?.Bucket == SecurityBucket.KnownMiner)
                {
                    finding.Bucket = SecurityBucket.Confirmed;
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            log?.Invoke($"Process scan note: {ex.Message}", LogLevel.Warning);
        }

        // --- Persistence: services ---
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DisplayName, PathName, State, StartMode FROM Win32_Service");
            foreach (ManagementObject svc in searcher.Get())
            {
                ct.ThrowIfCancellationRequested();
                string? binary = ExtractExePath(svc["PathName"]?.ToString());
                if (string.IsNullOrWhiteSpace(binary)) continue;
                AttachPersistence(GetOrCreate, byPath, findings, binary,
                    f => f.ServiceNames.Add(svc["Name"]!.ToString()!),
                    log);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { log?.Invoke($"Service persistence scan note: {ex.Message}", LogLevel.Warning); }

        // --- Persistence: scheduled tasks ---
        try
        {
            var (_, output) = VendorTelemetryService.RunCapture("schtasks.exe", "/Query /FO LIST /V");
            string? taskName = null, runCmd = null;
            void FlushTask()
            {
                if (string.IsNullOrWhiteSpace(taskName) || string.IsNullOrWhiteSpace(runCmd)) return;
                string? binary = ExtractExePath(runCmd);
                if (!string.IsNullOrWhiteSpace(binary))
                {
                    string captured = taskName;
                    AttachPersistence(GetOrCreate, byPath, findings, binary,
                        f => f.TaskPaths.Add(captured), log);
                }
                else if (runCmd.Contains("powershell", StringComparison.OrdinalIgnoreCase) &&
                         (runCmd.Contains("-enc", StringComparison.OrdinalIgnoreCase) ||
                          runCmd.Contains("DownloadString", StringComparison.OrdinalIgnoreCase)))
                {
                    var f = new SecurityFinding { Title = Path.GetFileName(taskName), Bucket = SecurityBucket.Suspicious };
                    f.TaskPaths.Add(taskName);
                    f.Evidence.Add($"Scheduled task runs encoded/download PowerShell: {runCmd[..Math.Min(160, runCmd.Length)]}");
                    findings.Add(f);
                }
            }

            foreach (string raw in output.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.StartsWith("TaskName:", StringComparison.OrdinalIgnoreCase)) { FlushTask(); taskName = line[9..].Trim(); runCmd = null; }
                else if (line.StartsWith("Task To Run:", StringComparison.OrdinalIgnoreCase)) runCmd = line[12..].Trim();
            }
            FlushTask();
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { log?.Invoke($"Task persistence scan note: {ex.Message}", LogLevel.Warning); }

        // --- Persistence: Run keys ---
        foreach (var (hive, subKey) in new[]
        {
            (RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
            (RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
            (RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce"),
            (RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce"),
        })
        {
            try
            {
                using var key = RegistryKey.OpenBaseKey(hive, RegistryView.Default).OpenSubKey(subKey);
                if (key == null) continue;
                foreach (string valueName in key.GetValueNames())
                {
                    string? binary = ExtractExePath(key.GetValue(valueName)?.ToString());
                    if (string.IsNullOrWhiteSpace(binary)) continue;
                    string vn = valueName;
                    AttachPersistence(GetOrCreate, byPath, findings, binary,
                        f => f.RunKeyValues.Add((hive.ToString(), subKey, vn)), log);
                }
            }
            catch (Exception ex)
            {
                log?.Invoke($"Run-key scan note ({hive}): {ex.Message}", LogLevel.Warning);
            }
        }

        // --- Persistence: WMI event consumers ---
        try
        {
            var scope = new ManagementScope(@"root\subscription");
            foreach (string cls in new[] { "CommandLineEventConsumer", "ActiveScriptEventConsumer" })
            {
                using var searcher = new ManagementObjectSearcher(scope,
                    new ObjectQuery($"SELECT Name, {(cls == "CommandLineEventConsumer" ? "CommandLineTemplate" : "ScriptText")} FROM {cls}"));
                foreach (ManagementObject mo in searcher.Get())
                {
                    string cname = mo["Name"]?.ToString() ?? string.Empty;
                    string detail = mo[cls == "CommandLineEventConsumer" ? "CommandLineTemplate" : "ScriptText"]?.ToString() ?? string.Empty;
                    string? binary = ExtractExePath(detail);
                    var f = new SecurityFinding
                    {
                        Title = string.IsNullOrWhiteSpace(cname) ? cls : cname,
                        Bucket = SecurityBucket.Suspicious,
                    };
                    f.WmiConsumers.Add((cls, cname));
                    f.Evidence.Add($"WMI {cls} '{cname}' persists via an event subscription: {detail[..Math.Min(160, detail.Length)]}");
                    if (!string.IsNullOrWhiteSpace(binary)) f.BinaryPaths.Add(binary);
                    findings.Add(f);
                }
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"WMI persistence scan note: {ex.Message}", LogLevel.Warning);
        }

        // Escalate: unsigned/user-dir binaries that also hold persistence are confirmed.
        // Signed binaries never escalate on location alone.
        foreach (var finding in findings)
        {
            bool hasPersistence = finding.ServiceNames.Count + finding.TaskPaths.Count +
                                  finding.RunKeyValues.Count + finding.WmiConsumers.Count > 0;
            // Per-user app installs (unsigned indie apps in AppData) are common
            // and legit; only temp/public staging is damning enough to escalate.
            if (hasPersistence && finding.BinaryPaths.Any(p =>
                    !CheckSigned(p).Signed &&
                    (p.Replace('/', '\\').Contains(@"\Temp\", StringComparison.OrdinalIgnoreCase) ||
                     p.Replace('/', '\\').Contains(@"\Users\Public\", StringComparison.OrdinalIgnoreCase))))
            {
                finding.Evidence.Add("Binary in a user-writable location is referenced by persistence (service/task/Run key/WMI).");
                if (finding.Bucket == SecurityBucket.Suspicious)
                {
                    finding.Bucket = SecurityBucket.Confirmed;
                }
            }
        }

        return findings
            .OrderBy(f => f.Bucket)
            .ThenBy(f => f.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static SecurityBucket Escalate(SecurityBucket current, SecurityBucket next)
    {
        // Confirmed > Suspicious > KnownMiner for conflict resolution.
        int Rank(SecurityBucket b) => b switch
        {
            SecurityBucket.Confirmed => 3,
            SecurityBucket.Suspicious => 2,
            _ => 1,
        };
        return Rank(next) > Rank(current) ? next : current;
    }

    private static void AttachPersistence(
        Func<string, string, SecurityFinding> getOrCreate,
        Dictionary<string, SecurityFinding> byPath,
        List<SecurityFinding> findings,
        string binary,
        Action<SecurityFinding> attach,
        Action<string, LogLevel>? log)
    {
        // Only correlate persistence with an existing finding, OR create a
        // suspicious finding when the persisted binary itself is in a user dir.
        if (byPath.TryGetValue(binary, out var existing))
        {
            attach(existing);
            existing.Evidence.Add("Referenced by installed persistence (see removal list).");
            return;
        }

        if (SecurityClassifier.IsInUserWritableDir(binary) && File.Exists(binary))
        {
            var (signed, signer) = CheckSigned(binary);
            var verdict = SecurityClassifier.Classify(new ProcessSnapshot(0, Path.GetFileName(binary), binary, null, signed, signer));
            if (verdict == null && signed)
            {
                // Signed software registering itself as a service/task from a
                // shared location (Defender platform binaries are the archetype)
                // is normal installed software, not persistence malware.
                return;
            }
            var f = getOrCreate(binary, Path.GetFileName(binary));
            attach(f);
            if (verdict != null)
            {
                f.Bucket = verdict.Value.Bucket;
                foreach (string e in verdict.Value.Evidence)
                {
                    if (!f.Evidence.Contains(e)) f.Evidence.Add(e);
                }
            }
            else
            {
                f.Bucket = SecurityBucket.Suspicious;
                f.Evidence.Add("Unsigned binary in a user-writable location is installed as persistence.");
                f.Evidence.Add("Binary is unsigned.");
            }
        }
        _ = log;
    }

    internal static (bool Signed, string? Signer) CheckSigned(string path)
    {
        try
        {
            // CreateFromSignedFile is the only extractor for an Authenticode signature
            // embedded in a PE image; X509CertificateLoader handles cert files, not PEs.
#pragma warning disable SYSLIB0057
            using var cert = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            return (cert != null, (cert as X509Certificate2)?.GetNameInfo(X509NameType.SimpleName, false));
        }
        catch
        {
            return (false, null);
        }
    }

    internal static string? ExtractExePath(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        string c = command.Trim();
        string expanded;
        try { expanded = Environment.ExpandEnvironmentVariables(c); } catch { expanded = c; }

        if (expanded.StartsWith('"'))
        {
            int end = expanded.IndexOf('"', 1);
            if (end > 1) return expanded[1..end];
        }
        int exe = expanded.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe >= 0)
        {
            string candidate = expanded[..(exe + 4)].Trim();
            // Drop a leading switch if the command started with one.
            int space = candidate.LastIndexOf(' ');
            return space > 0 ? candidate[(space + 1)..] : candidate;
        }
        return null;
    }
}

/// <summary>
/// Confirmed-item removal: pinned re-verified process kill → persistence removal
/// (services/tasks/Run keys/WMI) → permanent file deletion through the existing
/// validated pipeline → verification. Permanent by design (decided); the UI
/// preview states irreversibility explicitly.
/// </summary>
public static class MalwareRemovalService
{
    public static IReadOnlyList<string> RemoveFinding(
        SecurityFinding finding, Action<string, LogLevel>? log = null)
    {
        ArgumentNullException.ThrowIfNull(finding);
        var results = new List<string>();

        // 1) Processes — re-verify identity at kill time (pinned).
        foreach (int pid in finding.ProcessIds.Distinct())
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                string? currentPath = null;
                try { currentPath = proc.MainModule?.FileName; } catch { /* access varies */ }
                bool pathOk = finding.BinaryPaths.Count == 0 ||
                              finding.BinaryPaths.Any(b => string.Equals(b, currentPath, StringComparison.OrdinalIgnoreCase));
                if (!pathOk)
                {
                    results.Add($"PID {pid}: skipped (process identity changed since scan).");
                    continue;
                }
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(3000);
                results.Add($"PID {pid} ({proc.ProcessName}): terminated.");
                log?.Invoke($"Security: terminated process {proc.ProcessName} (PID {pid}).", LogLevel.Warning);
            }
            catch (Exception ex)
            {
                results.Add($"PID {pid}: could not terminate ({ex.Message}).");
            }
        }

        // 2) Persistence.
        foreach (string svc in finding.ServiceNames)
        {
            VendorTelemetryService.RunCapture("sc.exe", $"stop \"{svc}\"");
            var del = VendorTelemetryService.RunCapture("sc.exe", $"delete \"{svc}\"");
            results.Add(del.ExitCode == 0 ? $"Service '{svc}' removed." : $"Service '{svc}' removal failed ({del.ExitCode}).");
        }
        foreach (string task in finding.TaskPaths)
        {
            var del = VendorTelemetryService.RunCapture("schtasks.exe", $"/Delete /TN \"{task}\" /F");
            results.Add(del.ExitCode == 0 ? $"Task '{task}' removed." : $"Task '{task}' removal failed ({del.ExitCode}).");
        }
        foreach (var (hiveName, keyPath, valueName) in finding.RunKeyValues)
        {
            try
            {
                var hive = hiveName == "LocalMachine" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
                using var key = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64).OpenSubKey(keyPath, writable: true);
                key?.DeleteValue(valueName, throwOnMissingValue: false);
                results.Add($"Run value '{valueName}' removed ({hiveName}).");
            }
            catch (Exception ex)
            {
                results.Add($"Run value '{valueName}' removal failed ({ex.Message}).");
            }
        }
        foreach (var (cls, cname) in finding.WmiConsumers)
        {
            try
            {
                var scope = new ManagementScope(@"root\subscription");
                using var searcher = new ManagementObjectSearcher(scope,
                    new ObjectQuery($"SELECT * FROM {cls} WHERE Name = '{cname.Replace("'", "")}'"));
                foreach (ManagementObject mo in searcher.Get())
                {
                    mo.Delete();
                }
                results.Add($"WMI consumer '{cname}' removed.");
            }
            catch (Exception ex)
            {
                results.Add($"WMI consumer '{cname}' removal failed ({ex.Message}).");
            }
        }

        // 3) Files — permanent, through the validated delete pipeline.
        foreach (string path in finding.BinaryPaths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path))
                {
                    results.Add($"{path}: already gone.");
                    continue;
                }
                if (ProtectionPolicy.IsProtected(path, out string reason))
                {
                    results.Add($"{path}: refused — protected by policy ({reason}).");
                    continue;
                }
                bool deleted = CleanupExecutor.DeletePermanently(path, alreadyValidated: false, out int err, out string? detail);
                results.Add(deleted
                    ? $"{path}: deleted."
                    : $"{path}: deletion failed (Win32 {err}) {detail}");
                if (deleted) log?.Invoke($"Security: deleted {path}.", LogLevel.Warning);
            }
            catch (Exception ex)
            {
                results.Add($"{path}: failed ({ex.Message}).");
            }
        }

        return results;
    }
}
