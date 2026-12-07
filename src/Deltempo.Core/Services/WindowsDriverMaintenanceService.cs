using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Abstractions;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

/// <summary>
/// Why a published driver package is or is not reclaimable.
/// </summary>
public enum DriverPackageState
{
    /// <summary>At least one device currently binds to this package. Never touched.</summary>
    Bound,

    /// <summary>Not bound right now, but still installed (an oem*.inf copy exists in
    /// %WinDir%\INF). The device may simply be disconnected, so this is kept.</summary>
    Installed,

    /// <summary>Not bound, and a newer package with the same original INF name exists.
    /// This is the classic "old GPU/Bluetooth driver" leftover.</summary>
    Superseded,

    /// <summary>Not bound, not installed, and never claimed a device: staging residue
    /// left behind by an interrupted or replaced driver install.</summary>
    Staged
}

public class SupersededDriverPackage
{
    public string PublishedName { get; set; } = string.Empty; // e.g. oem80.inf
    public string OriginalName { get; set; } = string.Empty;  // e.g. ibtusb.inf
    public string ProviderName { get; set; } = string.Empty;  // e.g. Intel Corporation
    public string ClassName { get; set; } = string.Empty;     // e.g. Bluetooth
    public string DriverVersion { get; set; } = string.Empty;
    public DateTime? DriverDate { get; set; }
    public Version? ParsedVersion { get; set; }
    public long EstimatedSizeBytes { get; set; }
    public string FolderPath { get; set; } = string.Empty;
    public DriverPackageState State { get; set; } = DriverPackageState.Installed;
}

public class DriverStoreScanResult
{
    public long TotalSupersededBytes { get; set; }

    /// <summary>Reclaimable packages: superseded plus staged (see
    /// <see cref="DriverPackageState"/>). The name is kept for compatibility with the
    /// scan summary the UI has always consumed.</summary>
    public int SupersededPackageCount { get; set; }

    public List<SupersededDriverPackage> SupersededPackages { get; set; } = new();

    /// <summary>Packages currently bound to a device and therefore never targeted.</summary>
    public int BoundPackageCount { get; set; }

    /// <summary>Unbound packages retained because they are still installed.</summary>
    public int InstalledPackageCount { get; set; }

    /// <summary>Reclaimable packages that were never installed at all.</summary>
    public int StagedPackageCount { get; set; }
}

public record DriverMaintenanceResult(bool Success, long BytesFreed, int PackagesPurged, string Message)
{
    public void Deconstruct(out bool success, out string message)
    {
        success = Success;
        message = Message;
    }

    public void Deconstruct(out bool success, out long bytesFreed, out int packagesPurged, out string message)
    {
        success = Success;
        bytesFreed = BytesFreed;
        packagesPurged = PackagesPurged;
        message = Message;
    }

    public static implicit operator (bool Success, string Message)(DriverMaintenanceResult r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return (r.Success, r.Message);
    }
    public static implicit operator (bool Success, long BytesFreed, int PackagesPurged, string Message)(DriverMaintenanceResult r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return (r.Success, r.BytesFreed, r.PackagesPurged, r.Message);
    }
}

/// <summary>
/// Service managing Windows Plug-and-Play (PnP) driver package discovery and maintenance.
/// - Classifies every published package as bound / installed / superseded / staged.
/// - Reclaims only packages that are NOT bound to hardware and are either superseded by
///   a newer version of the same INF or were never installed at all.
/// - Deletes through <c>pnputil /delete-driver</c> with no force flag, so the Windows
///   driver store itself performs the final safety check.
/// - Never deletes a FileRepository folder directly: the store owns that layout.
/// - Purges DriverStore staging/temp areas and DriverState caches directly.
/// - Measures exact disk space reclaimed before and after execution.
/// </summary>
public static class WindowsDriverMaintenanceService
{
    private static string GetPnpUtilPath()
    {
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        // Use Sysnative if a 32-bit process is running on 64-bit Windows to avoid filesystem redirection
        if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
        {
            string sysnative = Path.Combine(winDir, "Sysnative", "pnputil.exe");
            if (File.Exists(sysnative)) return sysnative;
        }

        return Path.Combine(winDir, "System32", "pnputil.exe");
    }

    private static string GetDriverStoreRepositoryPath()
    {
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
        {
            string sysnative = Path.Combine(winDir, "Sysnative", "DriverStore", "FileRepository");
            if (Directory.Exists(sysnative)) return sysnative;
        }

        return Path.Combine(winDir, "System32", "DriverStore", "FileRepository");
    }

    private static string GetDriverStoreTempPath()
    {
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
        {
            string sysnative = Path.Combine(winDir, "Sysnative", "DriverStore", "Temp");
            if (Directory.Exists(sysnative)) return sysnative;
        }

        return Path.Combine(winDir, "System32", "DriverStore", "Temp");
    }

    private static string GetDriverStatePath()
    {
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
        {
            string sysnative = Path.Combine(winDir, "Sysnative", "DriverState");
            if (Directory.Exists(sysnative)) return sysnative;
        }

        return Path.Combine(winDir, "System32", "DriverState");
    }

    private static string GetInfDirectoryPath()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF");
    }

    public static long GetDriverStoreFileRepositorySize()
    {
        try
        {
            string repoDir = GetDriverStoreRepositoryPath();
            if (!Directory.Exists(repoDir)) return 0;

            long size = 0;
            var dirInfo = new DirectoryInfo(repoDir);
            var opt = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            };

            foreach (var f in dirInfo.EnumerateFiles("*", opt))
            {
                size += f.Length;
            }
            return size;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// Queries active devices to retrieve all published INF names currently bound to hardware.
    /// Used as a hard guardrail to never target an active device driver for deletion.
    /// Returns null when the enumeration itself failed (pnputil missing, process
    /// never started, timeout with partial output, or an exception): a failed
    /// enumeration must never masquerade as an authoritative empty set.
    /// </summary>
    public static HashSet<string>? GetActiveDeviceDriverInfs()
    {
        var activeInfs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string pnpUtil = GetPnpUtilPath();
        if (!File.Exists(pnpUtil))
        {
            Trace.WriteLine("[Deltempo] GetActiveDeviceDriverInfs: pnputil not found; bindings unknown.");
            return null;
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = pnpUtil,
                Arguments = "/enum-devices /drivers",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null) return null;

            string output = SystemProcessRunner.DrainOutputTracked(proc, TimeSpan.FromSeconds(30), out bool timedOut);
            if (timedOut)
            {
                Trace.WriteLine("[Deltempo] GetActiveDeviceDriverInfs: pnputil timed out; bindings unknown.");
                return null;
            }

            return ParseBoundDriverInfs(output);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] GetActiveDeviceDriverInfs error: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Extracts the driver packages actually bound to a device from
    /// pnputil /enum-devices /drivers output. Only the flush-left
    /// "Driver Name:" line is the device's active driver; the indented
    /// "Matching Drivers" ranked list below it reuses the same label and
    /// includes outranked (superseded) packages, which must not be treated
    /// as bound. Internal for tests.
    /// </summary>
    internal static HashSet<string> ParseBoundDriverInfs(string output)
    {
        var activeInfs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var reader = new StringReader(output);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            if (!line.StartsWith("Driver Name:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string inf = line.Substring("Driver Name:".Length).Trim();
            if (!string.IsNullOrEmpty(inf) && inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase))
            {
                activeInfs.Add(inf);
            }
        }

        return activeInfs;
    }

    /// <summary>
    /// Published packages that still have an oem*.inf copy in %WinDir%\INF, i.e. Windows
    /// considers them installed even when no device is bound to them right now.
    /// Returns null when the INF directory cannot be enumerated; a failed
    /// enumeration must never masquerade as "nothing is installed".
    /// </summary>
    public static HashSet<string>? GetInstalledOemInfNames()
    {
        var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string infDir = GetInfDirectoryPath();
            if (!Directory.Exists(infDir))
            {
                Trace.WriteLine("[Deltempo] GetInstalledOemInfNames: INF directory missing; installed set unknown.");
                return null;
            }

            foreach (string file in Directory.EnumerateFiles(infDir, "oem*.inf", SearchOption.TopDirectoryOnly))
            {
                installed.Add(Path.GetFileName(file));
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] GetInstalledOemInfNames error: {ex.Message}");
            return null;
        }

        return installed;
    }

    /// <summary>
    /// Assigns a <see cref="DriverPackageState"/> to every published package.
    /// </summary>
    /// <remarks>
    /// The ordering matters: an active binding always wins, because deleting the driver
    /// for connected hardware is never acceptable. Only then is superseded-ness and
    /// installation state consulted. A package whose device is merely unplugged stays
    /// <see cref="DriverPackageState.Installed"/> and is retained.
    ///
    /// A null <paramref name="activeInfs"/> means the binding enumeration failed:
    /// nothing can be proven unbound, so every package is kept as Installed.
    /// A null <paramref name="installedInfs"/> means the installed set is unknown:
    /// no package may be classified Staged (never installed) on that evidence.
    /// </remarks>
    public static List<SupersededDriverPackage> ClassifyDriverPackages(
        IEnumerable<SupersededDriverPackage> packages,
        ISet<string>? activeInfs,
        ISet<string>? installedInfs)
    {
        ArgumentNullException.ThrowIfNull(packages);

        var list = packages.ToList();
        var groups = list
            .Where(p => !string.IsNullOrWhiteSpace(p.OriginalName))
            .GroupBy(p => p.OriginalName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        foreach (var package in list)
        {
            if (string.IsNullOrWhiteSpace(package.PublishedName))
            {
                package.State = DriverPackageState.Installed;
                continue;
            }

            // Bindings unknown (enumeration failed): nothing is provably
            // unbound, so keep everything. Fail closed.
            if (activeInfs == null)
            {
                package.State = DriverPackageState.Installed;
                continue;
            }

            if (activeInfs.Contains(package.PublishedName))
            {
                package.State = DriverPackageState.Bound;
                continue;
            }

            bool newerExists = groups.TryGetValue(package.OriginalName, out var siblings) &&
                               siblings.Any(s => !ReferenceEquals(s, package) && IsNewer(s, package));
            if (newerExists)
            {
                package.State = DriverPackageState.Superseded;
                continue;
            }

            // Installed set unknown (enumeration failed): a package cannot be
            // proven never-installed, so Staged is unavailable. Fail closed.
            package.State = installedInfs != null && !installedInfs.Contains(package.PublishedName)
                ? DriverPackageState.Staged
                : DriverPackageState.Installed;
        }

        return list;
    }

    /// <summary>True when <paramref name="candidate"/> carries a later driver date, or an
    /// equal date and a later parsed version.</summary>
    private static bool IsNewer(SupersededDriverPackage candidate, SupersededDriverPackage reference)
    {
        DateTime candidateDate = candidate.DriverDate ?? DateTime.MinValue;
        DateTime referenceDate = reference.DriverDate ?? DateTime.MinValue;

        if (candidateDate != referenceDate) return candidateDate > referenceDate;

        Version candidateVersion = candidate.ParsedVersion ?? new Version(0, 0);
        Version referenceVersion = reference.ParsedVersion ?? new Version(0, 0);
        return candidateVersion > referenceVersion;
    }

    /// <summary>
    /// Scans DriverStore for third-party OEM driver packages that can be reclaimed:
    /// superseded versions and packages that were never installed. Does not require
    /// elevation to scan.
    /// </summary>
    public static async Task<DriverStoreScanResult> ScanSupersededDriverPackagesAsync(CancellationToken ct = default)
    {
        return await Task.Run(() => ScanInternal(ct), ct).ConfigureAwait(false);
    }

    private static DriverStoreScanResult ScanInternal(CancellationToken ct)
    {
        var result = new DriverStoreScanResult();
        try
        {
            if (ct.IsCancellationRequested) return result;

            string pnpUtil = GetPnpUtilPath();
            if (!File.Exists(pnpUtil)) return result;

            var psi = new ProcessStartInfo
            {
                FileName = pnpUtil,
                Arguments = "/enum-drivers",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null) return result;

            string output = SystemProcessRunner.DrainOutputTracked(proc, TimeSpan.FromSeconds(45), out bool enumTimedOut);
            if (enumTimedOut)
            {
                // Partial inventory after a timeout is not authoritative: a
                // package missing from it simply vanishes from the scan, and
                // a partial list could misclassify the rest. Fail closed.
                Trace.WriteLine("[Deltempo] ScanSupersededDriverPackagesAsync: pnputil enum-drivers timed out; returning empty scan.");
                return result;
            }

            if (ct.IsCancellationRequested) return result;

            var allPackages = ParsePnpUtilOutput(output);
            if (allPackages.Count == 0) return result;

            var activeInfs = GetActiveDeviceDriverInfs();
            var installedInfs = GetInstalledOemInfNames();

            var classified = ClassifyDriverPackages(allPackages, activeInfs, installedInfs);

            result.BoundPackageCount = classified.Count(p => p.State == DriverPackageState.Bound);
            result.InstalledPackageCount = classified.Count(p => p.State == DriverPackageState.Installed);
            result.StagedPackageCount = classified.Count(p => p.State == DriverPackageState.Staged);

            var candidates = classified
                .Where(p => p.State is DriverPackageState.Superseded or DriverPackageState.Staged)
                .Where(p => !string.IsNullOrWhiteSpace(p.PublishedName))
                .OrderBy(p => p.OriginalName, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(p => p.DriverDate ?? DateTime.MinValue)
                .ToList();

            if (candidates.Count == 0) return result;

            string repoDir = GetDriverStoreRepositoryPath();
            // Only candidate originals are ever looked up in the index, so
            // scope the (hashing) index build to them: hashing every INF in
            // the store (~800 folders) per scan bought nothing for the
            // packages that are actually being sized.
            var candidateOriginals = candidates
                .Select(p => p.OriginalName)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var index = BuildRepositoryIndex(repoDir, ct, candidateOriginals);
            var assignedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var folderSizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

            foreach (var package in candidates)
            {
                if (ct.IsCancellationRequested) break;

                string? folder = ResolvePackageFolder(package, repoDir, index, installedInfs, assignedFolders, ct);
                if (folder != null)
                {
                    assignedFolders.Add(folder);
                    if (!folderSizes.TryGetValue(folder, out long size))
                    {
                        size = CalculateDirectorySize(folder);
                        folderSizes[folder] = size;
                    }

                    package.FolderPath = folder;
                    package.EstimatedSizeBytes = size;
                }

                result.SupersededPackages.Add(package);
                result.TotalSupersededBytes += package.EstimatedSizeBytes;
            }

            result.SupersededPackageCount = result.SupersededPackages.Count;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] ScanSupersededDriverPackagesAsync exception: {ex.Message}");
        }

        return result;
    }

    /// <summary>
    /// Executes Deltempo's DriverStore maintenance:
    /// 1. Queries active hardware bindings to guard all in-use drivers.
    /// 2. Deletes superseded and never-installed packages via PnPUtil (no force flag).
    /// 3. Purges DriverStore Temp and DriverState staging areas.
    /// 4. Measures exact disk space reclaimed and verifies what remains.
    /// Requires administrator privileges.
    /// </summary>
    public static async Task<DriverMaintenanceResult> RunPnpDriverCleanAsync(
        Action<string, LogLevel>? logAction = null,
        CancellationToken ct = default)
    {
        if (!ElevationService.IsRunAsAdmin())
        {
            logAction?.Invoke("Administrator privileges required to execute Windows PnP driver maintenance.", LogLevel.Warning);
            return new DriverMaintenanceResult(false, 0, 0, "Administrator privileges required to execute Windows PnP driver maintenance.");
        }

        return await Task.Run(async () =>
        {
            try
            {
                if (ct.IsCancellationRequested)
                {
                    return new DriverMaintenanceResult(false, 0, 0, "Operation cancelled.");
                }

                logAction?.Invoke("Starting Deltempo Native DriverStore & obsolete driver package maintenance...", LogLevel.Info);

                long initialRepoBytes = GetDriverStoreFileRepositorySize();

                var scan = ScanInternal(ct);
                logAction?.Invoke(
                    $"DriverStore inventory: {scan.BoundPackageCount} active, {scan.InstalledPackageCount} installed (device may be disconnected), " +
                    $"{scan.SupersededPackages.Count} reclaimable ({scan.StagedPackageCount} never installed).",
                    LogLevel.Info);

                string pnpUtil = GetPnpUtilPath();
                int purgedCount = 0;
                long estimatedPurgedBytes = 0;

                // Re-read bindings immediately before deletion: a device could have been
                // connected between the scan and now, which would make a candidate live.
                // If either re-read fails, the guard state is unknown and no
                // deletion may proceed on it. Fail closed.
                var activeDeviceInfs = GetActiveDeviceDriverInfs();
                var installedDeviceInfs = GetInstalledOemInfNames();
                bool bindingsVerified = activeDeviceInfs != null && installedDeviceInfs != null;
                if (!bindingsVerified)
                {
                    logAction?.Invoke("Preserved all driver packages: binding/installation re-check failed, refusing to delete on unverified state.", LogLevel.Warning);
                }

                foreach (var pkg in scan.SupersededPackages)
                {
                    if (!bindingsVerified) break;
                    if (ct.IsCancellationRequested) break;
                    if (string.IsNullOrWhiteSpace(pkg.PublishedName)) continue;

                    if (activeDeviceInfs!.Contains(pkg.PublishedName))
                    {
                        logAction?.Invoke($"Preserved active hardware driver {pkg.PublishedName} ({pkg.OriginalName}): bound to current device", LogLevel.Info);
                        continue;
                    }

                    // A package classified Staged at scan time may have been
                    // installed since; re-check before deleting it.
                    if (pkg.State == DriverPackageState.Staged && installedDeviceInfs!.Contains(pkg.PublishedName))
                    {
                        logAction?.Invoke($"Preserved driver package {pkg.PublishedName} ({pkg.OriginalName}): installed since the scan", LogLevel.Info);
                        continue;
                    }

                    try
                    {
                        var result = await SystemProcessRunner.Instance.RunAsync(
                            pnpUtil,
                            $"/delete-driver \"{pkg.PublishedName}\"",
                            TimeSpan.FromMinutes(2),
                            ct).ConfigureAwait(false);

                        if (result.ExitCode == 0)
                        {
                            purgedCount++;
                            estimatedPurgedBytes += pkg.EstimatedSizeBytes;
                            logAction?.Invoke(
                                $"Purged obsolete driver package: {pkg.PublishedName} ({pkg.OriginalName} {pkg.DriverVersion}, {pkg.State})",
                                LogLevel.Info);
                        }
                        else
                        {
                            string detail = FirstMeaningfulLine(result.StandardOutput, result.StandardError);
                            logAction?.Invoke(
                                $"Preserved driver package {pkg.PublishedName} ({pkg.OriginalName}): " +
                                $"{(result.TimedOut ? "timed out" : $"Windows refused removal (exit {result.ExitCode})")}" +
                                (detail.Length > 0 ? $" - {detail}" : string.Empty),
                                LogLevel.Info);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Trace.WriteLine($"[Deltempo] PnPUtil delete failed for {pkg.PublishedName}: {ex.Message}");
                    }
                }

                // Purge DriverStore Temp and DriverState staging areas directly
                long stagingFreed = PurgeDriverStagingDirectories(logAction, ct);

                // Measure exact DriverStore disk space reclaimed
                long finalRepoBytes = GetDriverStoreFileRepositorySize();
                long actualRepoFreedBytes = Math.Max(0, initialRepoBytes - finalRepoBytes);
                long measuredFreedBytes = actualRepoFreedBytes + stagingFreed;
                bool pendingReboot = measuredFreedBytes == 0 && purgedCount > 0;
                // A package removed by pnputil whose payload Windows still holds for a
                // pending reboot is NOT reclaimed yet. Reporting its estimated size as
                // freed made the cleaner look stronger than it actually was.
                long reportedFreedBytes = pendingReboot ? 0 : measuredFreedBytes;

                var remaining = ScanInternal(ct);
                int remainingCount = remaining.SupersededPackages.Count;

                if (purgedCount > 0)
                {
                    string detail = pendingReboot
                        ? $"{purgedCount} packages removed; about {TargetFolderInfo.FormatBytes(estimatedPurgedBytes)} is released after the next reboot"
                        : $"{purgedCount} obsolete driver packages purged";
                    logAction?.Invoke(
                        $"Deltempo Driver Maintenance completed: {TargetFolderInfo.FormatBytes(reportedFreedBytes)} reclaimed " +
                        $"({detail}, {remainingCount} still pending).",
                        LogLevel.Success);
                    return new DriverMaintenanceResult(
                        true,
                        reportedFreedBytes,
                        purgedCount,
                        $"Purged {purgedCount} obsolete driver packages ({TargetFolderInfo.FormatBytes(reportedFreedBytes)} reclaimed)." +
                        (remainingCount > 0 ? $" {remainingCount} package(s) need a reboot or are still in use." : string.Empty));
                }

                logAction?.Invoke(
                    reportedFreedBytes > 0
                        ? $"Deltempo Driver Maintenance completed: {TargetFolderInfo.FormatBytes(reportedFreedBytes)} of staging cache reclaimed. No obsolete driver packages to remove."
                        : "Deltempo Driver Maintenance completed: All installed drivers are active or still required by a device.",
                    LogLevel.Info);

                return new DriverMaintenanceResult(
                    true,
                    reportedFreedBytes,
                    0,
                    reportedFreedBytes > 0
                        ? $"Reclaimed {TargetFolderInfo.FormatBytes(reportedFreedBytes)} of driver staging cache."
                        : "Driver store is already clean. All packages are active or required.");
            }
            catch (OperationCanceledException)
            {
                return new DriverMaintenanceResult(false, 0, 0, "Operation cancelled.");
            }
            catch (Exception ex)
            {
                logAction?.Invoke($"Driver Maintenance note: {ex.Message}", LogLevel.Warning);
                return new DriverMaintenanceResult(false, 0, 0, ex.Message);
            }
        }, ct).ConfigureAwait(false);
    }

    private static string FirstMeaningfulLine(string stdout, string stderr)
    {
        foreach (string raw in (stdout + "\n" + stderr).Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.Equals("Microsoft PnP Utility", StringComparison.OrdinalIgnoreCase)) continue;
            return line.Length > 220 ? line[..220] : line;
        }

        return string.Empty;
    }

    /// <summary>
    /// Iterative deep scan for any reparse point beneath <paramref name="root"/>
    /// (the root itself excluded). Never descends into a link, so junction
    /// cycles cannot hang it.
    /// </summary>
    private static bool ContainsReparsePoint(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);

        var opts = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            AttributesToSkip = 0
        };

        while (pending.Count > 0)
        {
            var current = pending.Pop();

            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = new DirectoryInfo(current).EnumerateFileSystemInfos("*", opts);
            }
            catch
            {
                continue;
            }

            foreach (var entry in entries)
            {
                try
                {
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        return true;
                    }
                    if (entry is DirectoryInfo)
                    {
                        pending.Push(entry.FullName);
                    }
                }
                catch
                {
                    // Best effort per entry; a vanished entry is not a link.
                }
            }
        }

        return false;
    }

    private static long PurgeDriverStagingDirectories(Action<string, LogLevel>? logAction, CancellationToken ct)
    {
        long freedBytes = 0;
        string[] stagingDirs = [GetDriverStoreTempPath(), GetDriverStatePath()];

        foreach (var dir in stagingDirs)
        {
            if (ct.IsCancellationRequested) break;
            if (!Directory.Exists(dir)) continue;

            // The same invariant that guards root-leftover purges applies here: a recursive
            // delete removes a whole subtree in one syscall, so the per-file policy check
            // never runs for its descendants. Fail closed instead of sweeping them away.
            if (PathSecurity.IsReparsePointOrLink(dir))
            {
                logAction?.Invoke($"Safety shield kept '{dir}': it is a junction or symbolic link.", LogLevel.Warning);
                continue;
            }

            if (ProtectionPolicy.TryGetProtectedDescendant(dir, out string protectedSubtree))
            {
                logAction?.Invoke($"Safety shield kept '{dir}': it contains protected application data ('{protectedSubtree}').", LogLevel.Warning);
                continue;
            }

            try
            {
                var dirInfo = new DirectoryInfo(dir);

                // Never descend through links: a junction planted in a driver staging folder
                // would otherwise make this sweep delete the target tree.
                var options = new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    RecurseSubdirectories = true,
                    AttributesToSkip = FileAttributes.ReparsePoint
                };

                foreach (var file in dirInfo.EnumerateFiles("*", options))
                {
                    if (ct.IsCancellationRequested) break;
                    try
                    {
                        long len = file.Length;
                        file.Attributes = FileAttributes.Normal;
                        file.Delete();
                        freedBytes += len;
                    }
                    catch (Exception ex)
                    {
                        Trace.WriteLine($"[Deltempo] Driver staging file skipped '{file.FullName}': {ex.Message}");
                    }
                }

                foreach (var subDir in dirInfo.EnumerateDirectories("*", SearchOption.TopDirectoryOnly))
                {
                    if (ct.IsCancellationRequested) break;
                    if (PathSecurity.IsReparsePointOrLink(subDir.FullName))
                    {
                        logAction?.Invoke($"Safety shield kept '{subDir.FullName}': junction or symbolic link.", LogLevel.Warning);
                        continue;
                    }

                    // A junction nested deeper in the subtree would make the
                    // recursive delete remove the target tree's contents, so
                    // scan the whole subtree before Delete(true).
                    if (ContainsReparsePoint(subDir.FullName))
                    {
                        logAction?.Invoke($"Safety shield kept '{subDir.FullName}': contains a junction or symbolic link.", LogLevel.Warning);
                        continue;
                    }

                    try
                    {
                        subDir.Delete(true);
                    }
                    catch (Exception ex)
                    {
                        Trace.WriteLine($"[Deltempo] Driver staging directory skipped '{subDir.FullName}': {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[Deltempo] PurgeDriverStagingDirectories error for {dir}: {ex.Message}");
            }
        }

        if (freedBytes > 0)
        {
            logAction?.Invoke($"Purged {TargetFolderInfo.FormatBytes(freedBytes)} from DriverStore staging and DriverState caches.", LogLevel.Info);
        }

        return freedBytes;
    }

    // ─── Repository mapping ─────────────────────────────────────────────
    //
    // PnPUtil reports a published (oemNN.inf) name, while the disk payload lives in
    // DriverStore\FileRepository\<original>.inf_<arch>_<hash>. A published package's
    // folder is resolved in two ways:
    //   1. Installed packages: %WinDir%\INF\oemNN.inf is byte-identical to the store's
    //      INF, so a SHA-256 match maps the package to exactly one folder.
    //   2. Anything else: match the INF's DriverVer against each candidate folder.

    private sealed class RepositoryIndex
    {
        public Dictionary<string, string> FolderByInfHash { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<string>> FoldersByOriginalName { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private static RepositoryIndex BuildRepositoryIndex(string repoDir, CancellationToken ct, ISet<string> candidateOriginalNames)
    {
        var index = new RepositoryIndex();
        if (!Directory.Exists(repoDir)) return index;

        IEnumerable<string> folders;
        try
        {
            folders = Directory.EnumerateDirectories(repoDir);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] BuildRepositoryIndex enumeration failed: {ex.Message}");
            return index;
        }

        foreach (string folder in folders)
        {
            if (ct.IsCancellationRequested) break;

            string folderName = Path.GetFileName(folder);
            int underscore = folderName.IndexOf('_');
            if (underscore <= 0) continue;

            string originalName = folderName[..underscore];
            if (!candidateOriginalNames.Contains(originalName))
            {
                continue;
            }

            if (!index.FoldersByOriginalName.TryGetValue(originalName, out var list))
            {
                list = new List<string>();
                index.FoldersByOriginalName[originalName] = list;
            }
            list.Add(folder);

            string infPath = Path.Combine(folder, originalName);
            if (!File.Exists(infPath))
            {
                try
                {
                    infPath = Directory.EnumerateFiles(folder, "*.inf", SearchOption.TopDirectoryOnly).FirstOrDefault() ?? string.Empty;
                }
                catch
                {
                    infPath = string.Empty;
                }
            }

            if (infPath.Length > 0)
            {
                string? hash = TryHashFile(infPath);
                if (hash != null) index.FolderByInfHash[hash] = folder;
            }
        }

        return index;
    }

    private static string? ResolvePackageFolder(
        SupersededDriverPackage package,
        string repoDir,
        RepositoryIndex index,
        ISet<string>? installedInfs,
        ISet<string> assignedFolders,
        CancellationToken ct)
    {
        if (!Directory.Exists(repoDir)) return null;

        // 1. Installed package: hash the oemNN.inf copy Windows keeps for uninstall/repair.
        if (installedInfs != null && installedInfs.Contains(package.PublishedName))
        {
            string oemInf = Path.Combine(GetInfDirectoryPath(), package.PublishedName);
            string? hash = TryHashFile(oemInf);
            if (hash != null &&
                index.FolderByInfHash.TryGetValue(hash, out string? mapped) &&
                !assignedFolders.Contains(mapped))
            {
                return mapped;
            }
        }

        // 2. Match the package's DriverVer against the store INF of each same-named folder.
        if (!index.FoldersByOriginalName.TryGetValue(package.OriginalName, out var candidates))
        {
            return null;
        }

        foreach (string folder in candidates)
        {
            if (ct.IsCancellationRequested) break;
            if (assignedFolders.Contains(folder)) continue;

            string infPath = Path.Combine(folder, package.OriginalName);
            if (!File.Exists(infPath))
            {
                try
                {
                    infPath = Directory.EnumerateFiles(folder, "*.inf", SearchOption.TopDirectoryOnly).FirstOrDefault() ?? string.Empty;
                }
                catch
                {
                    infPath = string.Empty;
                }
            }

            if (infPath.Length == 0) continue;
            if (!TryReadDriverVer(infPath, out DateTime date, out Version? version)) continue;

            bool dateMatches = package.DriverDate == null || date.Date == package.DriverDate.Value.Date;
            bool versionMatches = package.ParsedVersion == null || (version != null && version == package.ParsedVersion);

            if (dateMatches && versionMatches) return folder;
        }

        // A single candidate is unambiguous even if its DriverVer could not be parsed.
        if (candidates.Count == 1 && !assignedFolders.Contains(candidates[0]))
        {
            return candidates[0];
        }

        return null;
    }

    private static bool TryReadDriverVer(string infPath, out DateTime date, out Version? version)
    {
        date = DateTime.MinValue;
        version = null;

        try
        {
            if (!File.Exists(infPath)) return false;

            // DriverVer sits in the [Version] section near the top; no need to read the
            // whole file for multi-megabyte .inf packages.
            foreach (string raw in File.ReadLines(infPath).Take(200))
            {
                string line = raw.Trim();
                if (!line.StartsWith("DriverVer", StringComparison.OrdinalIgnoreCase)) continue;

                int equals = line.IndexOf('=');
                if (equals < 0) return false;

                string value = line[(equals + 1)..].Trim();
                string[] parts = value.Split(',', StringSplitOptions.TrimEntries);
                if (parts.Length > 0 && DateTime.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime parsedDate))
                {
                    date = parsedDate;
                }
                if (parts.Length > 1)
                {
                    if (Version.TryParse(parts[1], out Version? parsedVersion))
                    {
                        version = parsedVersion;
                    }
                }

                return date != DateTime.MinValue || version != null;
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] TryReadDriverVer failed for {infPath}: {ex.Message}");
        }

        return false;
    }

    private static string? TryHashFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            byte[] hash = SHA256.HashData(stream);
            return Convert.ToHexString(hash);
        }
        catch
        {
            return null;
        }
    }

    public static List<SupersededDriverPackage> ParsePnpUtilOutput(string output)
    {
        var list = new List<SupersededDriverPackage>();
        if (string.IsNullOrWhiteSpace(output)) return list;

        using var reader = new StringReader(output);
        string? line;
        SupersededDriverPackage? current = null;

        while ((line = reader.ReadLine()) != null)
        {
            line = line.Trim();
            if (line.StartsWith("Published Name:", StringComparison.OrdinalIgnoreCase))
            {
                if (current != null && !string.IsNullOrEmpty(current.OriginalName))
                {
                    list.Add(current);
                }
                current = new SupersededDriverPackage
                {
                    PublishedName = line.Substring("Published Name:".Length).Trim()
                };
            }
            else if (current != null)
            {
                if (line.StartsWith("Original Name:", StringComparison.OrdinalIgnoreCase))
                {
                    current.OriginalName = line.Substring("Original Name:".Length).Trim();
                }
                else if (line.StartsWith("Provider Name:", StringComparison.OrdinalIgnoreCase))
                {
                    current.ProviderName = line.Substring("Provider Name:".Length).Trim();
                }
                else if (line.StartsWith("Class Name:", StringComparison.OrdinalIgnoreCase))
                {
                    current.ClassName = line.Substring("Class Name:".Length).Trim();
                }
                else if (line.StartsWith("Driver Version:", StringComparison.OrdinalIgnoreCase))
                {
                    string verStr = line.Substring("Driver Version:".Length).Trim();
                    current.DriverVersion = verStr;
                    var parts = verStr.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length > 0 && DateTime.TryParse(parts[0], out var dt))
                    {
                        current.DriverDate = dt;
                    }
                    if (parts.Length > 1)
                    {
                        string vOnly = parts[1].Trim();
                        if (Version.TryParse(vOnly, out var ver))
                        {
                            current.ParsedVersion = ver;
                        }
                    }
                }
            }
        }

        if (current != null && !string.IsNullOrEmpty(current.OriginalName))
        {
            list.Add(current);
        }

        return list;
    }

    private static long CalculateDirectorySize(string path)
    {
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return 0;
        try
        {
            long size = 0;
            var dir = new DirectoryInfo(path);
            var opt = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            };

            foreach (var file in dir.EnumerateFiles("*", opt))
            {
                size += file.Length;
            }
            return size;
        }
        catch
        {
            return 0;
        }
    }
}
