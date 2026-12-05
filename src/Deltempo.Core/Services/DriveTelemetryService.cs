using System.IO;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

public static class DriveTelemetryService
{
    /// <summary>
    /// Real system-drive figures only. If Windows refuses the query the result carries
    /// zero sizes and MeasurementSucceeded=false; the UI says "unavailable" instead of
    /// inventing a plausible-looking disk.
    /// </summary>
    public static DriveTelemetryInfo GetSystemDriveTelemetry()
    {
        try
        {
            var systemDrivePath = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var drive = new DriveInfo(systemDrivePath);

            long totalBytes = 0;
            long freeBytes = 0;
            string volumeLabel = "Local Disk";

            try { totalBytes = drive.TotalSize; } catch { }
            try { freeBytes = drive.AvailableFreeSpace; } catch { }
            try { volumeLabel = string.IsNullOrEmpty(drive.VolumeLabel) ? "Local Disk" : drive.VolumeLabel; } catch { }

            return new DriveTelemetryInfo
            {
                DriveLetter = drive.Name.TrimEnd('\\'),
                VolumeLabel = volumeLabel,
                TotalBytes = totalBytes,
                FreeBytes = freeBytes,
                MeasurementSucceeded = totalBytes > 0
            };
        }
        catch
        {
            return new DriveTelemetryInfo
            {
                DriveLetter = "C:",
                VolumeLabel = "Local Disk",
                TotalBytes = 0,
                FreeBytes = 0,
                MeasurementSucceeded = false
            };
        }
    }
}
