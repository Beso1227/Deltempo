using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;


public static partial class RootLeftoverScannerService
{
    private static readonly HashSet<string> ProtectedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "System32", "SysWOW64", "Program Files", "Program Files (x86)",
        "Users", "Default", "Public", "Microsoft", "AppData", "Local", "Roaming",
        "LocalLow", "ProgramData", "Common Files", "Windows Defender", "SoftwareDistribution",
        "Documents", "Desktop", "Downloads", "Pictures", "Music", "Videos", "Saved Games",
        "dotnet", "Microsoft.NET", "WindowsApps", "Windows Defender Advanced Threat Protection",
        "Microsoft Visual Studio", "Package Cache", "Microsoft SDKs", "Windows Kits",

        // Windhawk's own folders are active mod/configuration state, never leftovers.
        "Windhawk"
    };

    /// <summary>
    /// Folders that belong to the user rather than to an application. A match under one of
    /// these roots is still worth showing - apps do leave folders in Documents - but it must
    /// never be pre-selected: "Select Recommended" and an unreviewed purge would otherwise
    /// delete the user's documents, saves, or shared Public files.
    /// </summary>
    private static readonly HashSet<string> UserDocumentRoots = BuildUserDocumentRoots();

    internal static bool IsUserDocumentRoot(string? root)
    {
        if (string.IsNullOrWhiteSpace(root)) return false;

        try
        {
            return UserDocumentRoots.Contains(Path.GetFullPath(root).TrimEnd('\\', '/'));
        }
        catch
        {
            return false;
        }
    }

    private static HashSet<string> BuildUserDocumentRoots()
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        void Add(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try { roots.Add(Path.GetFullPath(path).TrimEnd('\\', '/')); } catch { }
        }

        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments));
        Add(Path.Combine(profile, "Public"));
        Add(Path.Combine(profile, "Saved Games"));

        return roots;
    }

    private static readonly HashSet<string> ProtectedRegistryRootNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Windows", "Classes", "Clients", "Policies", "RegisteredApplications",
        "Security", "System", "SYSTEM", "HARDWARE", "SAM", ".NETFramework", ".NET",
        "Microsoft .NET Framework", "Windows Defender", "Windows Mail", "Windows Media Player",

        // Windhawk stores its enabled-mod state in its own registry keys.
        "Windhawk"
    };

    /// <summary>
    /// Captures a lightweight pre-uninstall snapshot of files and registry keys associated with the application.
    /// Used for differential residual comparison after official uninstaller execution.
    /// </summary>
    public static async Task<AppTraceSnapshot> CreateSnapshotAsync(InstalledAppItem app, CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var snapshot = new AppTraceSnapshot
            {
                AppName = app.DisplayName,
                InstallLocation = app.InstallLocation
            };

            if (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
            {
                try
                {
                    // InstallLocation is where the installer happened to write, not proof the app
                    // owns the whole folder: users install unrelated apps into one shared folder
                    // (D:\Setups). Recording every file there made each unrelated installer a
                    // High-confidence "unremoved residual" once the uninstaller left it alone.
                    // Only inventory files this app provably owns.
                    bool installOwned = InstallLocationOwnership.IsDirectoryOwnedByApp(app, app.InstallLocation);

                    // Skip reparse points: the baseline snapshot is an inventory of files the app actually owns,
                    // and following a link would record files from a shared tree it does not own
                    // (duplicated once per link).
                    foreach (var file in Directory.EnumerateFiles(app.InstallLocation, "*", new EnumerationOptions
                    {
                        IgnoreInaccessible = true,
                        RecurseSubdirectories = true,
                        AttributesToSkip = FileAttributes.ReparsePoint
                    }))
                    {
                        if (ct.IsCancellationRequested) break;

                        if (!installOwned &&
                            !InstallLocationOwnership.IsFileOwnedByApp(app, file, app.InstallLocation))
                        {
                            continue;
                        }

                        snapshot.ExistingFiles.Add(file);
                    }
                }
                catch { }
            }

            if (!string.IsNullOrWhiteSpace(app.RegistryKeyPath))
            {
                snapshot.ExistingRegistryKeys.Add(app.RegistryKeyPath);
            }

            return snapshot;
        }, ct);
    }

    /// <summary>
    /// Scans the system across 12 distinct vectors for root leftovers of the specified application.
    /// Supports pre-uninstall snapshot comparison to identify unremoved residuals with high precision.
    /// </summary>
    public static async Task<RootScanResult> ScanAppTracesAsync(InstalledAppItem app, AppTraceSnapshot? snapshot = null, CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var items = new List<LeftoverItem>();
            if (string.IsNullOrWhiteSpace(app.DisplayName) || app.DisplayName.Length < 2)
            {
                return new RootScanResult { AppName = app.DisplayName, Items = items };
            }

            // 1. Scan File System Leftovers (Candidate roots + Snapshot diffs)
            ScanFileSystemLeftovers(app, items, snapshot);

            // 2. Scan Windows Registry Leftovers (Software, App Paths, Run)
            ScanRegistryLeftovers(app, items);

            // 3. Scan Shortcuts (Start Menu & Desktop)
            ScanShortcutLeftovers(app, items);

            // 4. Scan Services, Drivers & Scheduled Tasks
            ScanServiceAndTaskLeftovers(app, items);

            // 5. Scan Explorer Context Menu & Shell Extension Handlers
            ScanShellExtensionLeftovers(app, items);

            // 6. Scan Windows Firewall Rules
            ScanFirewallRules(app, items);

            // 7. Scan URL Protocol Schemes
            ScanProtocolSchemeLeftovers(app, items);

            // 8. Scan COM CLSID & TypeLib Registrations
            ScanComClsidLeftovers(app, items);

            // 9. Scan Environment PATH Variable Remnants
            ScanEnvironmentPathLeftovers(app, items);

            // 10. Scan Shared DLL Registrations
            ScanSharedDllLeftovers(app, items);

            // 11. Scan Windows Event Log Sources & Crash Dumps
            ScanEventLogAndCrashDumpLeftovers(app, items);

            // 12. Scan AppX / MSIX Modern Container Residues
            ScanAppxPackageStateLeftovers(app, items);

            // Deduplicate items by PathOrKey + SubKeyOrValueName + TargetPath + Type
            var distinctItems = items
                .GroupBy(i => $"{i.Type}_{i.PathOrKey}_{i.SubKeyOrValueName}_{i.TargetPath}", StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();

            return new RootScanResult
            {
                AppName = app.DisplayName,
                Items = distinctItems
            };
        }, ct);
    }

    private static void ScanFileSystemLeftovers(InstalledAppItem app, List<LeftoverItem> items, AppTraceSnapshot? snapshot)
    {
        // Vector 1A: Check explicit InstallLocation.
        //
        // The registry value says where the app was installed, not that the folder belongs to
        // it. When the app lives directly in a shared container (D:\Setups and similar), the
        // folder is the user's, not the app's: proposing it as "Main Installation Directory"
        // made select all + purge delete every other app and installer in that folder. Only a
        // name-proven folder may be proposed whole; inside a shared container, propose just the
        // entries whose names prove they belong to this app.
        if (!string.IsNullOrWhiteSpace(app.InstallLocation) &&
            Directory.Exists(app.InstallLocation) &&
            InstalledAppService.IsSafeToDeleteResidual(app.InstallLocation))
        {
            if (InstallLocationOwnership.IsDirectoryOwnedByApp(app, app.InstallLocation))
            {
                long size = CalculateDirectorySizeSafe(app.InstallLocation);
                items.Add(new LeftoverItem
                {
                    Type = LeftoverType.Directory,
                    PathOrKey = app.InstallLocation,
                    Description = "Main Installation Directory",
                    SizeBytes = size,
                    Confidence = LeftoverConfidence.High,
                    IsSelected = true
                });
            }
            else
            {
                ScanSharedInstallContainer(app, app.InstallLocation, items);
            }
        }

        // Vector 1B: Search candidate roots.
        //
        // A folder under Documents/Public/Saved Games is the user's data, not the
        // app's private cache: apps legitimately keep projects, saves and exports
        // there. Those roots are still scanned so a real leftover is visible, but
        // every hit is forced to Low confidence and left unticked, so neither
        // "Select Recommended" nor the default purge can delete user documents.
        var candidateRoots = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VirtualStore", "Program Files"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VirtualStore", "Program Files (x86)"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Downloaded Installations"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Downloaded Installations"),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Public")
        };

        foreach (var root in candidateRoots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            bool reviewOnly = IsUserDocumentRoot(root);

            // Pattern: Root\<App>. The DisplayName is a marketing string, so "PDFgear 1.2.3" ships a
            // folder called "PDFgear" and an exact join would miss it. Probe every folder name the
            // app plausibly owns, version suffixes stripped. A single-token candidate ("Adobe" from
            // "Adobe Acrobat Reader") matches many unrelated folders, so it is emitted Low
            // confidence and left unselected for explicit review.
            foreach (var candidate in AppIdentity.FolderNameCandidates(app.DisplayName))
            {
                CheckAndAddDirectory(
                    Path.Combine(root, candidate.Name),
                    candidate.IsWeak ? "Possible Application Data Folder" : "Application Cache/Data Folder",
                    candidate.IsWeak ? LeftoverConfidence.Low : LeftoverConfidence.Medium,
                    items,
                    reviewOnly: reviewOnly);
            }

            // Pattern: Root\<Publisher>\<App>
            if (!string.IsNullOrWhiteSpace(app.Publisher) &&
                app.Publisher.Length >= 3 &&
                !ProtectedDirectoryNames.Contains(app.Publisher))
            {
                foreach (var candidate in AppIdentity.FolderNameCandidates(app.DisplayName))
                {
                    CheckAndAddDirectory(
                        Path.Combine(root, app.Publisher, candidate.Name),
                        candidate.IsWeak ? "Possible Publisher Application Folder" : "Publisher Application Data Folder",
                        candidate.IsWeak ? LeftoverConfidence.Low : LeftoverConfidence.High,
                        items,
                        reviewOnly: reviewOnly);
                }
            }
        }

        // Vector 1C: Snapshot differential comparison
        if (snapshot != null && snapshot.ExistingFiles.Count > 0)
        {
            string snapshotInstall = !string.IsNullOrWhiteSpace(snapshot.InstallLocation)
                ? snapshot.InstallLocation
                : app.InstallLocation;

            bool installOwned = !string.IsNullOrWhiteSpace(snapshotInstall) &&
                                InstallLocationOwnership.IsDirectoryOwnedByApp(app, snapshotInstall);

            foreach (var snapFile in snapshot.ExistingFiles)
            {
                if (!File.Exists(snapFile)) continue;

                // Defense in depth: a snapshot is only an inventory of app-owned files. If it
                // was captured by an older build (or built by hand) it may still contain paths
                // from a shared folder, so the ownership proof is re-applied here.
                if (!installOwned &&
                    !InstallLocationOwnership.IsFileOwnedByApp(app, snapFile, snapshotInstall))
                {
                    continue;
                }

                if (!items.Any(i => string.Equals(i.PathOrKey, snapFile, StringComparison.OrdinalIgnoreCase)))
                {
                    long size = 0;
                    try { size = new FileInfo(snapFile).Length; } catch { }

                    items.Add(new LeftoverItem
                    {
                        Type = LeftoverType.File,
                        PathOrKey = snapFile,
                        Description = "Unremoved Residual (Pre-Uninstall Verified)",
                        SizeBytes = size,
                        Confidence = LeftoverConfidence.High,
                        IsSelected = true
                    });
                }
            }
        }
    }

    /// <summary>
    /// Scans a shared install container (<c>D:\Setups</c>) without ever proposing the container
    /// itself. Only direct children whose names prove they belong to the app are surfaced:
    /// an app-named folder is High confidence and selected, an app-named file (typically the
    /// setup executable) is Medium and left unselected for explicit review.
    /// </summary>
    private static void ScanSharedInstallContainer(InstalledAppItem app, string container, List<LeftoverItem> items)
    {
        try
        {
            foreach (var childDir in Directory.EnumerateDirectories(container))
            {
                if (!InstallLocationOwnership.IsDirectoryOwnedByApp(app, childDir)) continue;
                if (!InstalledAppService.IsSafeToDeleteResidual(childDir)) continue;
                if (items.Any(i => string.Equals(i.PathOrKey, childDir, StringComparison.OrdinalIgnoreCase))) continue;

                long size = CalculateDirectorySizeSafe(childDir);
                items.Add(new LeftoverItem
                {
                    Type = LeftoverType.Directory,
                    PathOrKey = childDir,
                    Description = "Application Folder (shared install location)",
                    SizeBytes = size,
                    Confidence = LeftoverConfidence.High,
                    IsSelected = true
                });
            }

            foreach (var childFile in Directory.EnumerateFiles(container))
            {
                if (!InstallLocationOwnership.IsFileOwnedByApp(app, childFile, container)) continue;
                if (items.Any(i => string.Equals(i.PathOrKey, childFile, StringComparison.OrdinalIgnoreCase))) continue;

                long size = 0;
                try { size = new FileInfo(childFile).Length; } catch { }

                items.Add(new LeftoverItem
                {
                    Type = LeftoverType.File,
                    PathOrKey = childFile,
                    Description = "Application File (shared install location)",
                    SizeBytes = size,
                    Confidence = LeftoverConfidence.Medium,
                    IsSelected = false
                });
            }
        }
        catch { }
    }

    private static void CheckAndAddDirectory(
        string dirPath,
        string desc,
        LeftoverConfidence confidence,
        List<LeftoverItem> items,
        bool reviewOnly = false)
    {
        try
        {
            if (Directory.Exists(dirPath) && InstalledAppService.IsSafeToDeleteResidual(dirPath))
            {
                // Double check it's not already added
                if (!items.Any(i => string.Equals(i.PathOrKey, dirPath, StringComparison.OrdinalIgnoreCase)))
                {
                    long size = CalculateDirectorySizeSafe(dirPath);
                    items.Add(new LeftoverItem
                    {
                        Type = LeftoverType.Directory,
                        PathOrKey = dirPath,
                        Description = reviewOnly
                            ? $"{desc} - user documents, review before deleting"
                            : desc,
                        SizeBytes = size,
                        Confidence = reviewOnly ? LeftoverConfidence.Low : confidence,
                        IsSelected = !reviewOnly && confidence != LeftoverConfidence.Low
                    });
                }
            }
        }
        catch { }
    }

    private static void ScanRegistryLeftovers(InstalledAppItem app, List<LeftoverItem> items)
    {
        // Vector 2A: Software Keys in HKCU & HKLM
        CheckSoftwareKey(Registry.CurrentUser, @"Software", app.DisplayName, app.Publisher, items, "HKCU");
        CheckSoftwareKey(Registry.LocalMachine, @"SOFTWARE", app.DisplayName, app.Publisher, items, "HKLM");
        CheckSoftwareKey(Registry.LocalMachine, @"SOFTWARE\WOW6432Node", app.DisplayName, app.Publisher, items, "HKLM (32-bit)");

        // Vector 2B: App Paths
        string exeName = GetAppExeName(app);
        if (!string.IsNullOrWhiteSpace(exeName))
        {
            string appPathKey = $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exeName}";
            CheckSpecificRegistryKey(Registry.LocalMachine, appPathKey, "Application Execution Path Registration", LeftoverConfidence.High, items, "HKLM");
            CheckSpecificRegistryKey(Registry.CurrentUser, appPathKey, "User App Execution Path Registration", LeftoverConfidence.High, items, "HKCU");
        }

        // Vector 2C: Startup Run Entries
        ScanRegistryRunKey(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", app, items, "HKCU");
        ScanRegistryRunKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", app, items, "HKLM");

        // Vector 2D: Uninstall Keys (if orphaned or left behind)
        if (!string.IsNullOrWhiteSpace(app.RegistryKeyPath))
        {
            items.Add(new LeftoverItem
            {
                Type = LeftoverType.RegistryKey,
                PathOrKey = app.RegistryKeyPath,
                Description = "Windows Uninstall Entry",
                Confidence = LeftoverConfidence.High,
                IsSelected = true
            });
        }
    }

    private static void CheckSoftwareKey(RegistryKey rootKey, string baseSubKey, string appName, string publisher, List<LeftoverItem> items, string hiveName)
    {
        try
        {
            using var baseKey = rootKey.OpenSubKey(baseSubKey);
            if (baseKey == null) return;

            // Direct App subkey: Base\<App>
            if (!ProtectedRegistryRootNames.Contains(appName))
            {
                using var directAppKey = baseKey.OpenSubKey(appName);
                if (directAppKey != null)
                {
                    items.Add(new LeftoverItem
                    {
                        Type = LeftoverType.RegistryKey,
                        PathOrKey = $@"{hiveName}\{baseSubKey}\{appName}",
                        Description = $"{hiveName} Application Configuration Tree",
                        Confidence = LeftoverConfidence.Medium,
                        IsSelected = true
                    });
                }
            }

            // Publisher subkey: Base\<Publisher>\<App>
            if (!string.IsNullOrWhiteSpace(publisher) &&
                publisher.Length >= 3 &&
                !ProtectedRegistryRootNames.Contains(publisher))
            {
                using var pubKey = baseKey.OpenSubKey(publisher);
                if (pubKey != null)
                {
                    using var pubAppKey = pubKey.OpenSubKey(appName);
                    if (pubAppKey != null)
                    {
                        items.Add(new LeftoverItem
                        {
                            Type = LeftoverType.RegistryKey,
                            PathOrKey = $@"{hiveName}\{baseSubKey}\{publisher}\{appName}",
                            Description = $"{hiveName} Publisher Application Tree",
                            Confidence = LeftoverConfidence.High,
                            IsSelected = true
                        });
                    }
                }
            }
        }
        catch { }
    }

    private static void CheckSpecificRegistryKey(RegistryKey rootKey, string subKeyPath, string desc, LeftoverConfidence confidence, List<LeftoverItem> items, string hiveName)
    {
        try
        {
            using var subKey = rootKey.OpenSubKey(subKeyPath);
            if (subKey != null)
            {
                items.Add(new LeftoverItem
                {
                    Type = LeftoverType.RegistryKey,
                    PathOrKey = $@"{hiveName}\{subKeyPath}",
                    Description = desc,
                    Confidence = confidence,
                    IsSelected = true
                });
            }
        }
        catch { }
    }

    private static void ScanRegistryRunKey(RegistryKey rootKey, string runSubKeyPath, InstalledAppItem app, List<LeftoverItem> items, string hiveName)
    {
        try
        {
            using var runKey = rootKey.OpenSubKey(runSubKeyPath);
            if (runKey == null) return;

            foreach (var valName in runKey.GetValueNames())
            {
                string valData = runKey.GetValue(valName)?.ToString() ?? string.Empty;

                bool matchesName = string.Equals(valName, app.DisplayName, StringComparison.OrdinalIgnoreCase) ||
                                  valName.Contains(app.DisplayName, StringComparison.OrdinalIgnoreCase);

                bool matchesPath = !string.IsNullOrWhiteSpace(app.InstallLocation) &&
                                   valData.Contains(app.InstallLocation, StringComparison.OrdinalIgnoreCase);

                if (matchesName || matchesPath)
                {
                    items.Add(new LeftoverItem
                    {
                        Type = LeftoverType.RegistryValue,
                        PathOrKey = $@"{hiveName}\{runSubKeyPath}",
                        SubKeyOrValueName = valName,
                        Description = $"Startup Boot Entry: {valName}",
                        Confidence = matchesPath ? LeftoverConfidence.High : LeftoverConfidence.Medium,
                        IsSelected = true
                    });
                }
            }
        }
        catch { }
    }

    private static void ScanShortcutLeftovers(InstalledAppItem app, List<LeftoverItem> items)
    {
        var shortcutFolders = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs"),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
        };

        foreach (var folder in shortcutFolders)
        {
            if (!Directory.Exists(folder)) continue;

            try
            {
                // Check direct folder match in Start Menu (e.g. Programs\<App> or Programs\<Publisher>)
                var appDir = Path.Combine(folder, app.DisplayName);
                if (Directory.Exists(appDir) && InstalledAppService.IsSafeToDeleteResidual(appDir))
                {
                    items.Add(new LeftoverItem
                    {
                        Type = LeftoverType.Shortcut,
                        PathOrKey = appDir,
                        Description = "Start Menu Programs Folder",
                        Confidence = LeftoverConfidence.High,
                        IsSelected = true
                    });
                }

                // Check .lnk files matching app name
                var lnkFiles = Directory.GetFiles(folder, "*.lnk", SearchOption.AllDirectories);
                foreach (var lnk in lnkFiles)
                {
                    string lnkName = Path.GetFileNameWithoutExtension(lnk);
                    if (lnkName.Contains(app.DisplayName, StringComparison.OrdinalIgnoreCase))
                    {
                        items.Add(new LeftoverItem
                        {
                            Type = LeftoverType.Shortcut,
                            PathOrKey = lnk,
                            Description = "Application Shortcut Link",
                            Confidence = LeftoverConfidence.High,
                            IsSelected = true
                        });
                    }
                }
            }
            catch { }
        }
    }


    public static long CalculateDirectorySizeSafe(string dirPath) =>
        CalculateDirectorySizeSafe(dirPath, CancellationToken.None);

    /// <summary>
    /// Cancellation-aware size walk: polls <paramref name="ct"/> periodically
    /// during enumeration and returns the size measured so far when cancelled
    /// (a partial sum the caller must discard when <paramref name="ct"/> fired).
    /// </summary>
    public static long CalculateDirectorySizeSafe(string dirPath, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return 0;
        if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath)) return 0;

        try
        {
            var dirInfo = new DirectoryInfo(dirPath);
            // Skip reparse points while measuring. A junction to a shared store is otherwise
            // counted once per link, so the same bytes are reported repeatedly across a profile
            // that links one skill store into dozens of agent folders.
            long total = 0;
            int examined = 0;
            foreach (var fi in dirInfo.EnumerateFiles("*", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            }))
            {
                total += fi.Length;
                if ((++examined & 0x3FF) == 0 && ct.IsCancellationRequested)
                {
                    break;
                }
            }
            return total;
        }
        catch
        {
            return 0;
        }
    }

    private static string GetAppExeName(InstalledAppItem app)
    {
        if (!string.IsNullOrWhiteSpace(app.DisplayIcon))
        {
            string clean = app.DisplayIcon.Trim('\"', '\'');
            int commaIdx = clean.IndexOf(',');
            if (commaIdx > 0) clean = clean.Substring(0, commaIdx);
            if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFileName(clean);
            }
        }

        if (!string.IsNullOrWhiteSpace(app.UninstallString))
        {
            string clean = app.UninstallString.Trim('\"', '\'');
            int spaceIdx = clean.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (spaceIdx > 0)
            {
                string exePath = clean.Substring(0, spaceIdx + 4).Trim('\"');
                return Path.GetFileName(exePath);
            }
        }

        return string.Empty;
    }
}
