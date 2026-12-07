using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using WinTempCleaner.Core.Abstractions;

namespace WinTempCleaner.Services;

public static class TaskSchedulerService
{
    private const string TaskName = "DeltempoWeeklyMaintenance";

    private static string GetSchtasksPath()
    {
        string system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string fullPath = Path.Combine(system32, "schtasks.exe");
        return File.Exists(fullPath) ? fullPath : "schtasks.exe";
    }

    public static bool IsTaskScheduled()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = GetSchtasksPath(),
                Arguments = $"/query /tn \"{TaskName}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var proc = Process.Start(psi);
            if (proc == null) return false;
            proc.WaitForExit(3000);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static (bool Success, string Message) EnableWeeklyTask(string? customExePath = null)
    {
        try
        {
            string exePath = customExePath ?? GetCliExecutablePath();
            if (!File.Exists(exePath))
            {
                return (false, $"Deltempo executable not found at '{exePath}'");
            }

            // The task runs weekly at the highest privilege with no prompt.
            // If standard users can write the executable or its directory, the
            // scheduled binary could be swapped between runs and executed at
            // that privilege, so refuse to bind the task to such a location
            // (the portable-directory case this guard exists for).
            string? exeDirectory = Path.GetDirectoryName(Path.GetFullPath(exePath));
            if (!string.IsNullOrEmpty(exeDirectory) &&
                (IsWritableByUnprivilegedUsers(exeDirectory) || IsWritableByUnprivilegedUsers(exePath)))
            {
                return (false,
                    $"Refusing to schedule a highest-privilege task for '{exePath}': its location is writable " +
                    "by standard users, so the scheduled binary could be replaced between runs. " +
                    "Install Deltempo in a protected location (e.g. Program Files) and try again.");
            }

            string taskCommand = $"\\\"{exePath}\\\" smart-clean --yes";
            string args = $"/create /tn \"{TaskName}\" /tr \"{taskCommand}\" /sc weekly /d SUN /st 03:00 /f /rl HIGHEST";

            var psi = new ProcessStartInfo
            {
                FileName = GetSchtasksPath(),
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            // schtasks.exe can block indefinitely if it cannot reach the scheduler, and the
            // old ReadToEnd()-then-WaitForExit(5000) shape never applied the 5 s bound at all.
            ProcessExecutionResult result = SystemProcessRunner.Instance.Run(
                psi.FileName, psi.Arguments, TimeSpan.FromSeconds(5));

            if (result.TimedOut)
            {
                return (false, "schtasks.exe did not respond within 5 seconds.");
            }

            if (result.ExitCode == 0)
            {
                return (true, "Successfully scheduled Deltempo silent weekly maintenance for every Sunday at 03:00 AM.");
            }

            return (false, $"schtasks failed (Exit code {result.ExitCode}): {result.StandardError.Trim()}");
        }
        catch (Exception ex)
        {
            return (false, $"Error creating scheduled task: {ex.Message}");
        }
    }

    public static (bool Success, string Message) DisableWeeklyTask()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = GetSchtasksPath(),
                Arguments = $"/delete /tn \"{TaskName}\" /f",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            ProcessExecutionResult result = SystemProcessRunner.Instance.Run(
                psi.FileName, psi.Arguments, TimeSpan.FromSeconds(5));

            if (result.TimedOut)
            {
                return (false, "schtasks.exe did not respond within 5 seconds.");
            }

            if (result.ExitCode == 0)
            {
                return (true, "Deltempo scheduled maintenance task removed successfully.");
            }

            return (false, $"schtasks failed: {result.StandardError.Trim()}");
        }
        catch (Exception ex)
        {
            return (false, $"Error removing scheduled task: {ex.Message}");
        }
    }

    // SIDs for Everyone (S-1-1-0), Authenticated Users (S-1-5-11) and
    // Builtin Users (S-1-5-32-545): write access for any of these means a
    // standard user can replace the scheduled binary.
    private static readonly string[] UnprivilegedSidValues =
    [
        "S-1-1-0",
        "S-1-5-11",
        "S-1-5-32-545"
    ];

    private static readonly FileSystemRights UnprivilegedWriteRights =
        FileSystemRights.CreateFiles |
        FileSystemRights.AppendData |
        FileSystemRights.Delete |
        FileSystemRights.DeleteSubdirectoriesAndFiles;

    /// <summary>
    /// True when standard (non-admin) users hold an Allow rule granting write
    /// access to <paramref name="path"/> (file or directory, inherited rules
    /// included). Fails closed: an unreadable ACL is treated as writable.
    /// Internal for tests.
    /// </summary>
    internal static bool IsWritableByUnprivilegedUsers(string path)
    {
        try
        {
            FileSystemSecurity security = Directory.Exists(path)
                ? new DirectoryInfo(path).GetAccessControl()
                : new FileInfo(path).GetAccessControl();
            return IsWritableByUnprivilegedUsers(security);
        }
        catch
        {
            return true;
        }
    }

    internal static bool IsWritableByUnprivilegedUsers(FileSystemSecurity security)
    {
        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType != AccessControlType.Allow) continue;
            if ((rule.FileSystemRights & UnprivilegedWriteRights) == 0 &&
                rule.FileSystemRights != FileSystemRights.FullControl)
            {
                continue;
            }

            string sid = ((SecurityIdentifier)rule.IdentityReference).Value;
            if (UnprivilegedSidValues.Contains(sid, StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string GetCliExecutablePath()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string cliPath = Path.Combine(baseDir, "deltempo_cli.exe");
        if (File.Exists(cliPath)) return cliPath;

        string guiPath = Path.Combine(baseDir, "Deltempo.exe");
        if (File.Exists(guiPath)) return guiPath;

        return Process.GetCurrentProcess().MainModule?.FileName ?? cliPath;
    }
}
