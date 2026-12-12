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

public enum LeftoverType
{
    File,
    Directory,
    RegistryKey,
    RegistryValue,
    Shortcut,
    Service,
    ScheduledTask,
    EnvironmentPath
}

public enum LeftoverConfidence
{
    High,    // Guaranteed match (inside install directory, exact Software key, exact shortcut)
    Medium,  // High probability (matching AppData / ProgramData / Registry folder)
    Low      // Requires manual confirmation
}

public class LeftoverItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public LeftoverType Type { get; set; }
    public string PathOrKey { get; set; } = string.Empty;
    public string SubKeyOrValueName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? TargetPath { get; set; }
    public long SizeBytes { get; set; }
    public string FormattedSize => SizeBytes > 0 ? TargetFolderInfo.FormatBytes(SizeBytes) : string.Empty;
    public LeftoverConfidence Confidence { get; set; } = LeftoverConfidence.High;

    public string ConfidenceLabel => Confidence switch
    {
        LeftoverConfidence.High => "Certain",
        LeftoverConfidence.Medium => "Likely",
        _ => "Shared-uncertain"
    };

    public string ConfidenceHelp => Confidence switch
    {
        LeftoverConfidence.High => "Clearly belongs to this app: exact install path, registry key or shortcut.",
        LeftoverConfidence.Medium => "Probably belongs to this app: a matching AppData, ProgramData or registry folder.",
        _ => "Could be shared with another app. Complete erase includes it, but the safety shield still applies."
    };
    public bool IsSelected { get; set; } = true;

    public string TypeBadge => Type switch
    {
        LeftoverType.File => "File",
        LeftoverType.Directory => "Folder",
        LeftoverType.RegistryKey => "Registry Key",
        LeftoverType.RegistryValue => "Registry Value",
        LeftoverType.Shortcut => "Shortcut",
        LeftoverType.Service => "Service",
        LeftoverType.ScheduledTask => "Task",
        LeftoverType.EnvironmentPath => "Environment PATH",
        _ => "Item"
    };

    public string IconGlyph => Type switch
    {
        LeftoverType.File => "\uE8A5",
        LeftoverType.Directory => "\uE8B7",
        LeftoverType.RegistryKey => "\uE74C",
        LeftoverType.RegistryValue => "\uE8A5",
        LeftoverType.Shortcut => "\uE71B",
        LeftoverType.Service => "\uE9F5",
        LeftoverType.ScheduledTask => "\uE823",
        LeftoverType.EnvironmentPath => "\uE756",
        _ => "\uE74D"
    };
}

public class AppTraceSnapshot
{
    public string AppName { get; set; } = string.Empty;
    public string InstallLocation { get; set; } = string.Empty;
    public HashSet<string> ExistingFiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> ExistingRegistryKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTime CapturedAtUtc { get; set; } = DateTime.UtcNow;
}

public class RootScanResult
{
    public string AppName { get; set; } = string.Empty;
    public IReadOnlyList<LeftoverItem> Items { get; set; } = Array.Empty<LeftoverItem>();
    public long TotalSizeBytes => Items.Where(i => i.IsSelected).Sum(i => i.SizeBytes);
    public string FormattedTotalSize => TargetFolderInfo.FormatBytes(TotalSizeBytes);
    public int FileFolderCount => Items.Count(i => i.Type == LeftoverType.File || i.Type == LeftoverType.Directory);
    public int RegistryCount => Items.Count(i => i.Type == LeftoverType.RegistryKey || i.Type == LeftoverType.RegistryValue || i.Type == LeftoverType.EnvironmentPath);
    public int ShortcutCount => Items.Count(i => i.Type == LeftoverType.Shortcut);
    public int SystemCount => Items.Count(i => i.Type == LeftoverType.Service || i.Type == LeftoverType.ScheduledTask);
}
