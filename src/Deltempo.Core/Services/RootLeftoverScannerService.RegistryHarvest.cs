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
    private static void ScanServiceAndTaskLeftovers(InstalledAppItem app, List<LeftoverItem> items)
    {
        string cleanName = AppIdentity.Sanitize(app.DisplayName);

        // 1. Scan Windows Services and Kernel Drivers
        try
        {
            using var servicesKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
            if (servicesKey != null)
            {
                foreach (var svcName in servicesKey.GetSubKeyNames())
                {
                    if (ProtectedRegistryRootNames.Contains(svcName)) continue;

                    try
                    {
                        using var svc = servicesKey.OpenSubKey(svcName);
                        if (svc == null) continue;

                        string imagePath = svc.GetValue("ImagePath")?.ToString() ?? string.Empty;
                        string displayName = svc.GetValue("DisplayName")?.ToString() ?? string.Empty;
                        int svcType = svc.GetValue("Type") is int t ? t : 0;
                        bool isDriver = svcType == 1 || svcType == 2;

                        bool pathMatches = !string.IsNullOrWhiteSpace(app.InstallLocation) &&
                                           !string.IsNullOrWhiteSpace(imagePath) &&
                                           imagePath.Contains(app.InstallLocation, StringComparison.OrdinalIgnoreCase);

                        bool nameMatches = !string.IsNullOrWhiteSpace(cleanName) && cleanName.Length >= 4 &&
                                           (svcName.Contains(cleanName, StringComparison.OrdinalIgnoreCase) ||
                                            displayName.Contains(cleanName, StringComparison.OrdinalIgnoreCase));

                        if (pathMatches || (nameMatches && !File.Exists(imagePath.Trim('\"', '\''))))
                        {
                            string badge = isDriver ? "Kernel Driver" : "Windows Service";
                            items.Add(new LeftoverItem
                            {
                                Type = LeftoverType.Service,
                                PathOrKey = svcName,
                                Description = $"{badge}: {svcName} ({displayName})",
                                Confidence = pathMatches ? LeftoverConfidence.High : LeftoverConfidence.Medium,
                                IsSelected = true
                            });
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }

        // 2. Scan Scheduled Tasks
        try
        {
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string tasksDir = Path.Combine(winDir, "System32", "Tasks");
            if (Directory.Exists(tasksDir))
            {
                // Check direct folder in Tasks for publisher or app
                if (!string.IsNullOrWhiteSpace(app.Publisher) && app.Publisher.Length >= 3 && !ProtectedDirectoryNames.Contains(app.Publisher))
                {
                    string pubTaskDir = Path.Combine(tasksDir, app.Publisher);
                    if (Directory.Exists(pubTaskDir))
                    {
                        foreach (var taskFile in Directory.GetFiles(pubTaskDir, "*", SearchOption.AllDirectories))
                        {
                            string taskName = $"{app.Publisher}\\{Path.GetFileName(taskFile)}";
                            items.Add(new LeftoverItem
                            {
                                Type = LeftoverType.ScheduledTask,
                                PathOrKey = taskName,
                                Description = $"Scheduled Task: {taskName}",
                                Confidence = LeftoverConfidence.High,
                                IsSelected = true
                            });
                        }
                    }
                }

                // Check root tasks matching app name
                if (!string.IsNullOrWhiteSpace(cleanName) && cleanName.Length >= 4)
                {
                    foreach (var taskFile in Directory.GetFiles(tasksDir, "*", SearchOption.TopDirectoryOnly))
                    {
                        string fname = Path.GetFileName(taskFile);
                        if (fname.Contains(cleanName, StringComparison.OrdinalIgnoreCase))
                        {
                            items.Add(new LeftoverItem
                            {
                                Type = LeftoverType.ScheduledTask,
                                PathOrKey = fname,
                                Description = $"Scheduled Task: {fname}",
                                Confidence = LeftoverConfidence.High,
                                IsSelected = true
                            });
                        }
                    }
                }
            }
        }
        catch { }
    }

    private static void ScanShellExtensionLeftovers(InstalledAppItem app, List<LeftoverItem> items)
    {
        string[] shellKeys =
        {
            @"*\shellex\ContextMenuHandlers",
            @"Directory\shellex\ContextMenuHandlers",
            @"Directory\Background\shellex\ContextMenuHandlers",
            @"Drive\shellex\ContextMenuHandlers",
            @"AllFilesystemObjects\shellex\ContextMenuHandlers"
        };

        foreach (var relKey in shellKeys)
        {
            try
            {
                using var baseKey = Registry.ClassesRoot.OpenSubKey(relKey);
                if (baseKey == null) continue;

                foreach (var handlerName in baseKey.GetSubKeyNames())
                {
                    bool matchesName = handlerName.Contains(app.DisplayName, StringComparison.OrdinalIgnoreCase);
                    string clsid = string.Empty;

                    using var subKey = baseKey.OpenSubKey(handlerName);
                    if (subKey != null)
                    {
                        clsid = subKey.GetValue(null)?.ToString() ?? string.Empty;
                    }

                    bool matchesDll = false;
                    if (!string.IsNullOrWhiteSpace(clsid) && clsid.StartsWith("{") && !string.IsNullOrWhiteSpace(app.InstallLocation))
                    {
                        try
                        {
                            using var clsidKey = Registry.ClassesRoot.OpenSubKey($@"CLSID\{clsid}\InprocServer32");
                            string dllPath = clsidKey?.GetValue(null)?.ToString() ?? string.Empty;
                            if (!string.IsNullOrWhiteSpace(dllPath) && dllPath.Contains(app.InstallLocation, StringComparison.OrdinalIgnoreCase))
                            {
                                matchesDll = true;
                                items.Add(new LeftoverItem
                                {
                                    Type = LeftoverType.RegistryKey,
                                    PathOrKey = $@"HKCR\CLSID\{clsid}",
                                    Description = $"Shell Extension InProc COM Server: {handlerName}",
                                    Confidence = LeftoverConfidence.High,
                                    IsSelected = true
                                });
                            }
                        }
                        catch { }
                    }

                    if (matchesName || matchesDll)
                    {
                        items.Add(new LeftoverItem
                        {
                            Type = LeftoverType.RegistryKey,
                            PathOrKey = $@"HKCR\{relKey}\{handlerName}",
                            Description = $"Explorer Context Menu Handler: {handlerName}",
                            Confidence = LeftoverConfidence.High,
                            IsSelected = true
                        });
                    }
                }
            }
            catch { }
        }
    }

    private static void ScanFirewallRules(InstalledAppItem app, List<LeftoverItem> items)
    {
        if (string.IsNullOrWhiteSpace(app.InstallLocation) && string.IsNullOrWhiteSpace(app.DisplayName)) return;

        try
        {
            using var fwKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules");
            if (fwKey == null) return;

            foreach (var ruleName in fwKey.GetValueNames())
            {
                string ruleData = fwKey.GetValue(ruleName)?.ToString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(ruleData)) continue;

                bool matchesPath = !string.IsNullOrWhiteSpace(app.InstallLocation) &&
                                   ruleData.Contains(app.InstallLocation, StringComparison.OrdinalIgnoreCase);

                bool matchesName = !string.IsNullOrWhiteSpace(app.DisplayName) &&
                                   app.DisplayName.Length >= 4 &&
                                   ruleData.Contains($"Name={app.DisplayName}|", StringComparison.OrdinalIgnoreCase);

                if (matchesPath || matchesName)
                {
                    items.Add(new LeftoverItem
                    {
                        Type = LeftoverType.RegistryValue,
                        PathOrKey = @"HKLM\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules",
                        SubKeyOrValueName = ruleName,
                        Description = $"Windows Firewall Rule: {ruleName}",
                        Confidence = matchesPath ? LeftoverConfidence.High : LeftoverConfidence.Medium,
                        IsSelected = true
                    });
                }
            }
        }
        catch { }
    }

    private static void ScanProtocolSchemeLeftovers(InstalledAppItem app, List<LeftoverItem> items)
    {
        if (string.IsNullOrWhiteSpace(app.InstallLocation) && string.IsNullOrWhiteSpace(app.DisplayName)) return;

        try
        {
            // Fresh per-call handle: disposing the static Registry.ClassesRoot would
            // break every later HKCR access in the process.
            using var crKey = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, RegistryView.Default);
            if (crKey == null) return;

            // Check potential protocol schemes matching app name
            string scheme = app.DisplayName.ToLowerInvariant().Replace(" ", "");
            if (scheme.Length >= 3 && !ProtectedRegistryRootNames.Contains(scheme))
            {
                using var schemeKey = crKey.OpenSubKey(scheme);
                if (schemeKey != null && schemeKey.GetValue("URL Protocol") != null)
                {
                    using var cmdKey = schemeKey.OpenSubKey(@"shell\open\command");
                    string cmdVal = cmdKey?.GetValue(null)?.ToString() ?? string.Empty;

                    bool matches = (!string.IsNullOrWhiteSpace(app.InstallLocation) && cmdVal.Contains(app.InstallLocation, StringComparison.OrdinalIgnoreCase)) ||
                                   cmdVal.Contains(app.DisplayName, StringComparison.OrdinalIgnoreCase);

                    if (matches)
                    {
                        items.Add(new LeftoverItem
                        {
                            Type = LeftoverType.RegistryKey,
                            PathOrKey = $@"HKCR\{scheme}",
                            Description = $"Custom URL Protocol Scheme: {scheme}://",
                            Confidence = LeftoverConfidence.High,
                            IsSelected = true
                        });
                    }
                }
            }
        }
        catch { }
    }

    private static void ScanComClsidLeftovers(InstalledAppItem app, List<LeftoverItem> items)
    {
        if (string.IsNullOrWhiteSpace(app.InstallLocation) && string.IsNullOrWhiteSpace(app.DisplayName)) return;

        string cleanName = AppIdentity.Sanitize(app.DisplayName);
        string expLocation = !string.IsNullOrWhiteSpace(app.InstallLocation)
            ? Environment.ExpandEnvironmentVariables(app.InstallLocation.Trim('\"', '\'')).TrimEnd('\\')
            : string.Empty;

        // Vector: HKCR\CLSID and HKLM\SOFTWARE\Classes\CLSID
        RegistryKey[] clsidRoots = [Registry.ClassesRoot, Registry.LocalMachine];
        string[] clsidPaths = [@"CLSID", @"SOFTWARE\Classes\CLSID"];

        for (int r = 0; r < clsidRoots.Length; r++)
        {
            try
            {
                using var clsidBase = clsidRoots[r].OpenSubKey(clsidPaths[r]);
                if (clsidBase == null) continue;

                string hiveName = clsidRoots[r] == Registry.ClassesRoot ? "HKCR" : "HKLM";

                foreach (var clsid in clsidBase.GetSubKeyNames())
                {
                    if (!clsid.StartsWith("{") || !clsid.EndsWith("}")) continue;

                    try
                    {
                        using var clsidKey = clsidBase.OpenSubKey(clsid);
                        if (clsidKey == null) continue;

                        string defaultVal = clsidKey.GetValue(null)?.ToString() ?? string.Empty;
                        bool nameMatches = !string.IsNullOrWhiteSpace(cleanName) && cleanName.Length >= 4 &&
                                           defaultVal.Contains(cleanName, StringComparison.OrdinalIgnoreCase);

                        string serverPath = string.Empty;
                        using (var inproc = clsidKey.OpenSubKey("InprocServer32"))
                        {
                            if (inproc != null)
                            {
                                serverPath = inproc.GetValue(null)?.ToString() ?? string.Empty;
                            }
                        }

                        if (string.IsNullOrWhiteSpace(serverPath))
                        {
                            using var local = clsidKey.OpenSubKey("LocalServer32");
                            if (local != null)
                            {
                                serverPath = local.GetValue(null)?.ToString() ?? string.Empty;
                            }
                        }

                        bool pathMatches = !string.IsNullOrWhiteSpace(expLocation) &&
                                           !string.IsNullOrWhiteSpace(serverPath) &&
                                           serverPath.Contains(expLocation, StringComparison.OrdinalIgnoreCase);

                        if (pathMatches || (nameMatches && !string.IsNullOrWhiteSpace(serverPath) && !File.Exists(serverPath.Trim('\"'))))
                        {
                            string desc = !string.IsNullOrWhiteSpace(defaultVal)
                                ? $"COM CLSID Server ({defaultVal})"
                                : $"COM CLSID Server ({clsid})";

                            items.Add(new LeftoverItem
                            {
                                Type = LeftoverType.RegistryKey,
                                PathOrKey = $@"{hiveName}\{clsidPaths[r]}\{clsid}",
                                Description = desc,
                                Confidence = pathMatches ? LeftoverConfidence.High : LeftoverConfidence.Medium,
                                IsSelected = true
                            });
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }
    }

    private static void ScanEnvironmentPathLeftovers(InstalledAppItem app, List<LeftoverItem> items)
    {
        if (string.IsNullOrWhiteSpace(app.InstallLocation) && string.IsNullOrWhiteSpace(app.DisplayName)) return;

        string expLocation = !string.IsNullOrWhiteSpace(app.InstallLocation)
            ? Environment.ExpandEnvironmentVariables(app.InstallLocation.Trim('\"', '\'')).TrimEnd('\\')
            : string.Empty;

        // User PATH: HKCU\Environment -> Path
        // System PATH: HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment -> Path
        (RegistryKey rootKey, string subKey, string hiveName)[] pathKeys =
        [
            (Registry.CurrentUser, @"Environment", "HKCU"),
            (Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", "HKLM")
        ];

        foreach (var (root, sub, hive) in pathKeys)
        {
            try
            {
                using var key = root.OpenSubKey(sub);
                if (key == null) continue;

                string rawPath = key.GetValue("Path", null, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(rawPath)) continue;

                var segments = rawPath.Split(';', StringSplitOptions.RemoveEmptyEntries);
                foreach (var seg in segments)
                {
                    string trimmed = seg.Trim();
                    if (string.IsNullOrWhiteSpace(trimmed)) continue;

                    string expanded = Environment.ExpandEnvironmentVariables(trimmed).TrimEnd('\\');

                    // Skip protected system paths
                    if (ProtectedDirectoryNames.Any(p => string.Equals(Path.GetFileName(expanded), p, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    bool matchesLocation = !string.IsNullOrWhiteSpace(expLocation) &&
                                           (expanded.Equals(expLocation, StringComparison.OrdinalIgnoreCase) ||
                                            expanded.StartsWith(expLocation + "\\", StringComparison.OrdinalIgnoreCase));

                    bool matchesNameAndMissing = !string.IsNullOrWhiteSpace(app.DisplayName) &&
                                                 app.DisplayName.Length >= 4 &&
                                                 expanded.Contains(app.DisplayName, StringComparison.OrdinalIgnoreCase) &&
                                                 !Directory.Exists(expanded);

                    if (matchesLocation || matchesNameAndMissing)
                    {
                        items.Add(new LeftoverItem
                        {
                            Type = LeftoverType.EnvironmentPath,
                            PathOrKey = $@"{hive}\{sub}",
                            SubKeyOrValueName = "Path",
                            TargetPath = trimmed,
                            Description = $"Environment PATH Variable: {trimmed}",
                            Confidence = LeftoverConfidence.High,
                            IsSelected = true
                        });
                    }
                }
            }
            catch { }
        }
    }

    private static void ScanSharedDllLeftovers(InstalledAppItem app, List<LeftoverItem> items)
    {
        if (string.IsNullOrWhiteSpace(app.InstallLocation) && string.IsNullOrWhiteSpace(app.DisplayName)) return;

        string expLocation = !string.IsNullOrWhiteSpace(app.InstallLocation)
            ? Environment.ExpandEnvironmentVariables(app.InstallLocation.Trim('\"', '\'')).TrimEnd('\\')
            : string.Empty;

        string[] sharedDllKeys =
        [
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\SharedDLLs",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\SharedDLLs"
        ];

        foreach (var subKeyPath in sharedDllKeys)
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(subKeyPath);
                if (key == null) continue;

                foreach (var valName in key.GetValueNames())
                {
                    bool matchesLocation = !string.IsNullOrWhiteSpace(expLocation) &&
                                           valName.Contains(expLocation, StringComparison.OrdinalIgnoreCase);

                    bool matchesName = !string.IsNullOrWhiteSpace(app.DisplayName) &&
                                       app.DisplayName.Length >= 4 &&
                                       valName.Contains(app.DisplayName, StringComparison.OrdinalIgnoreCase) &&
                                       !File.Exists(valName);

                    if (matchesLocation || matchesName)
                    {
                        items.Add(new LeftoverItem
                        {
                            Type = LeftoverType.RegistryValue,
                            PathOrKey = $@"HKLM\{subKeyPath}",
                            SubKeyOrValueName = valName,
                            Description = $"Shared DLL Registration: {Path.GetFileName(valName)}",
                            Confidence = LeftoverConfidence.High,
                            IsSelected = true
                        });
                    }
                }
            }
            catch { }
        }
    }

    private static void ScanEventLogAndCrashDumpLeftovers(InstalledAppItem app, List<LeftoverItem> items)
    {
        string cleanName = AppIdentity.Sanitize(app.DisplayName);
        string exeName = GetAppExeName(app);
        string exeBase = !string.IsNullOrWhiteSpace(exeName) ? Path.GetFileNameWithoutExtension(exeName) : string.Empty;

        // 1. Windows Event Log Application Sources
        try
        {
            const string eventLogBase = @"SYSTEM\CurrentControlSet\Services\EventLog\Application";
            using var evKey = Registry.LocalMachine.OpenSubKey(eventLogBase);
            if (evKey != null)
            {
                foreach (var srcName in evKey.GetSubKeyNames())
                {
                    if (ProtectedRegistryRootNames.Contains(srcName)) continue;

                    bool nameMatches = (!string.IsNullOrWhiteSpace(cleanName) && cleanName.Length >= 4 &&
                                       srcName.Contains(cleanName, StringComparison.OrdinalIgnoreCase)) ||
                                       (!string.IsNullOrWhiteSpace(exeBase) && string.Equals(srcName, exeBase, StringComparison.OrdinalIgnoreCase));

                    bool pathMatches = false;
                    try
                    {
                        using var srcSub = evKey.OpenSubKey(srcName);
                        string msgFile = srcSub?.GetValue("EventMessageFile")?.ToString() ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(app.InstallLocation) &&
                            !string.IsNullOrWhiteSpace(msgFile) &&
                            msgFile.Contains(app.InstallLocation, StringComparison.OrdinalIgnoreCase))
                        {
                            pathMatches = true;
                        }
                    }
                    catch { }

                    if (nameMatches || pathMatches)
                    {
                        items.Add(new LeftoverItem
                        {
                            Type = LeftoverType.RegistryKey,
                            PathOrKey = $@"HKLM\{eventLogBase}\{srcName}",
                            Description = $"Windows Event Log Application Source: {srcName}",
                            Confidence = pathMatches ? LeftoverConfidence.High : LeftoverConfidence.Medium,
                            IsSelected = true
                        });
                    }
                }
            }
        }
        catch { }

        // 2. Application Crash Dumps (%LOCALAPPDATA%\CrashDumps)
        try
        {
            string crashDumpDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps");
            if (Directory.Exists(crashDumpDir))
            {
                var dumpFiles = Directory.GetFiles(crashDumpDir, "*.dmp");
                foreach (var dmp in dumpFiles)
                {
                    string fname = Path.GetFileName(dmp);
                    bool matches = (!string.IsNullOrWhiteSpace(exeBase) && fname.StartsWith(exeBase, StringComparison.OrdinalIgnoreCase)) ||
                                   (!string.IsNullOrWhiteSpace(cleanName) && cleanName.Length >= 4 && fname.Contains(cleanName, StringComparison.OrdinalIgnoreCase));

                    if (matches)
                    {
                        long size = 0;
                        try { size = new FileInfo(dmp).Length; } catch { }

                        items.Add(new LeftoverItem
                        {
                            Type = LeftoverType.File,
                            PathOrKey = dmp,
                            Description = $"Application Crash Dump: {fname}",
                            SizeBytes = size,
                            Confidence = LeftoverConfidence.High,
                            IsSelected = true
                        });
                    }
                }
            }
        }
        catch { }

        // 3. Windows Error Reporting (WER) ReportArchive
        try
        {
            string[] werRoots =
            [
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "WER", "ReportArchive"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER", "ReportArchive")
            ];

            foreach (var werRoot in werRoots)
            {
                if (!Directory.Exists(werRoot)) continue;

                foreach (var reportDir in Directory.GetDirectories(werRoot))
                {
                    string dirName = Path.GetFileName(reportDir);
                    bool matches = (!string.IsNullOrWhiteSpace(exeBase) && dirName.Contains(exeBase, StringComparison.OrdinalIgnoreCase)) ||
                                   (!string.IsNullOrWhiteSpace(cleanName) && cleanName.Length >= 4 && dirName.Contains(cleanName, StringComparison.OrdinalIgnoreCase));

                    if (matches && InstalledAppService.IsSafeToDeleteResidual(reportDir))
                    {
                        long size = CalculateDirectorySizeSafe(reportDir);
                        items.Add(new LeftoverItem
                        {
                            Type = LeftoverType.Directory,
                            PathOrKey = reportDir,
                            Description = $"WER Crash Report Archive: {dirName}",
                            SizeBytes = size,
                            Confidence = LeftoverConfidence.High,
                            IsSelected = true
                        });
                    }
                }
            }
        }
        catch { }
    }

    private static void ScanAppxPackageStateLeftovers(InstalledAppItem app, List<LeftoverItem> items)
    {
        string packagesRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
        if (!Directory.Exists(packagesRoot)) return;

        try
        {
            string targetFamily = string.Empty;
            if (!string.IsNullOrWhiteSpace(app.PackageFullName))
            {
                int firstUnderscore = app.PackageFullName.IndexOf('_');
                int lastUnderscore = app.PackageFullName.LastIndexOf('_');
                if (firstUnderscore > 0 && lastUnderscore > firstUnderscore)
                {
                    string namePrefix = app.PackageFullName.Substring(0, firstUnderscore);
                    string publisherId = app.PackageFullName.Substring(lastUnderscore + 1);
                    targetFamily = $"{namePrefix}_{publisherId}";
                }
            }

            string cleanName = AppIdentity.Sanitize(app.DisplayName).Replace(" ", "");

            foreach (var pkgDir in Directory.GetDirectories(packagesRoot))
            {
                string dirName = Path.GetFileName(pkgDir);

                bool matchesFamily = !string.IsNullOrWhiteSpace(targetFamily) &&
                                     dirName.StartsWith(targetFamily, StringComparison.OrdinalIgnoreCase);

                bool matchesName = app.IsWindowsStoreApp &&
                                   !string.IsNullOrWhiteSpace(cleanName) &&
                                   cleanName.Length >= 4 &&
                                   dirName.StartsWith(cleanName, StringComparison.OrdinalIgnoreCase);

                if ((matchesFamily || matchesName) && InstalledAppService.IsSafeToDeleteResidual(pkgDir))
                {
                    long size = CalculateDirectorySizeSafe(pkgDir);
                    items.Add(new LeftoverItem
                    {
                        Type = LeftoverType.Directory,
                        PathOrKey = pkgDir,
                        Description = $"Windows Store App Container State & Cache: {dirName}",
                        SizeBytes = size,
                        Confidence = LeftoverConfidence.High,
                        IsSelected = true
                    });
                }
            }
        }
        catch { }
    }
}
