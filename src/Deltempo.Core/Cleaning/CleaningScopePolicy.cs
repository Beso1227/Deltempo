using System;
using System.Collections.Generic;
using WinTempCleaner.Models;

namespace WinTempCleaner.Core.Cleaning;

/// <summary>
/// Single definition of cleaning scopes that are not ordinary filesystem folders on the
/// selected volume. These are handled by dedicated services (Recycle Bin shell, restore
/// points, DISM component store, driver packages) and must be excluded from volume-scoped
/// scans and executions.
/// </summary>
public static class CleaningScopePolicy
{
    /// <summary>Scope ids that are never filesystem-folder volume scopes.</summary>
    public static IReadOnlySet<string> ExcludedNonFolderScopeIds { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "RecycleBin",
            "SystemRestorePoints",
            "WinUpdateCleanup",
            "DeviceDriverPackages"
        };

    /// <summary>True when <paramref name="scopeId"/> names a service-managed non-folder scope.</summary>
    public static bool IsExcludedNonFolderScopeId(string? scopeId) =>
        !string.IsNullOrWhiteSpace(scopeId) && ExcludedNonFolderScopeIds.Contains(scopeId.Trim());

    /// <summary>
    /// True when the target is not an ordinary filesystem folder on the selected volume:
    /// a special shell scope, an orphaned app folder, or one of the service-managed scopes.
    /// </summary>
    public static bool IsNonVolumeFolderScope(TargetFolderInfo? target)
    {
        if (target is null)
        {
            return true;
        }

        return target.IsSpecialShellTarget ||
               target.IsOrphanedAppFolder ||
               IsExcludedNonFolderScopeId(target.Id);
    }
}
