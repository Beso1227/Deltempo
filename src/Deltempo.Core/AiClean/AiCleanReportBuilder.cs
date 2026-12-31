using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using WinTempCleaner.Models;
using WinTempCleaner.Services;

namespace WinTempCleaner.Core.AiClean;

/// <summary>
/// Builds the human-readable audit export from a persisted report by reusing the existing
/// <see cref="CleanerService.GenerateAuditReport"/> formatter and a real <see cref="CleanSummary"/>.
/// </summary>
public static class AiCleanReportBuilder
{
    public static string BuildAuditText(AiCleanReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var targets = report.Scopes
            .Select(scope => new TargetFolderInfo
            {
                Id = scope.ScopeId,
                Name = scope.Name,
                Category = scope.Category,
                StatusMessage = scope.StatusMessage
            })
            .ToList();

        var summary = new CleanSummary
        {
            TotalFreedBytes = report.VerifiedReclaimedBytes,
            TotalFilesDeleted = report.FilesDeleted,
            TotalFoldersDeleted = 0,
            TotalFilesSkipped = report.FilesSkipped,
            TotalFilesInUse = report.TotalFilesInUse,
            TotalFilesRecentShielded = report.TotalFilesRecentShielded,
            TotalFilesPolicyProtected = report.TotalFilesPolicyProtected,
            TotalFilesFailed = report.FilesFailed,
            ElapsedTime = TimeSpan.FromMilliseconds(Math.Max(0, report.ElapsedMilliseconds))
        };

        string existing = CleanerService.GenerateAuditReport(targets, summary, report.SafetyShieldEnabled);
        var sb = new StringBuilder();
        sb.AppendLine("AI CLEAN REPORT SUMMARY");
        sb.AppendLine($"Status                      : {report.Status}");
        sb.AppendLine($"Volume                      : {report.VolumeRoot.TrimEnd('\\')} ({report.DriveDisplayName})");
        sb.AppendLine($"Verified Reclaimed          : {TargetFolderInfo.FormatBytes(report.VerifiedReclaimedBytes)} ({report.VerifiedReclaimedBytes:N0} bytes)");
        sb.AppendLine($"Moved to Recycle Bin        : {TargetFolderInfo.FormatBytes(report.RecycledBytes)} ({report.RecycledBytes:N0} bytes; not counted as freed)");
        sb.AppendLine($"Files Deleted / Recycled    : {report.FilesDeleted:N0} / {report.FilesRecycled:N0}");
        sb.AppendLine($"Files Skipped / Failed      : {report.FilesSkipped:N0} / {report.FilesFailed:N0}");
        sb.AppendLine(FormatFreeSpaceLine(report));
        sb.AppendLine($"Elapsed                     : {TimeSpan.FromMilliseconds(Math.Max(0, report.ElapsedMilliseconds)).TotalSeconds:N1}s");
        sb.AppendLine($"AI Narration Source         : {report.AiProvenance}{(string.IsNullOrWhiteSpace(report.AiProviderUsed) ? string.Empty : $" ({report.AiProviderUsed})")}");
        if (!string.IsNullOrWhiteSpace(report.ErrorMessage))
        {
            sb.AppendLine($"Run Error                   : {report.ErrorMessage}");
        }
        sb.AppendLine();
        sb.Append(existing);
        return sb.ToString();
    }

    private static string FormatFreeSpaceLine(AiCleanReport report)
    {
        if (report.VolumeFreeSpaceDeltaBytes is long delta &&
            report.VolumeFreeSpaceBeforeBytes is long before &&
            report.VolumeFreeSpaceAfterBytes is long after)
        {
            return $"Volume Free-Space Delta     : {TargetFolderInfo.FormatBytes(Math.Abs(delta))} " +
                   $"{(delta >= 0 ? "increase" : "decrease")} " +
                   $"(before {TargetFolderInfo.FormatBytes(before)}, after {TargetFolderInfo.FormatBytes(after)}; " +
                   "may include unrelated system activity)";
        }

        return $"Volume Free-Space Delta     : unavailable{(string.IsNullOrWhiteSpace(report.VolumeFreeSpaceError) ? string.Empty : $" ({report.VolumeFreeSpaceError})")}";
    }
}
