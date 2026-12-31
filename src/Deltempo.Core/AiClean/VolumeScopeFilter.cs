using System.Collections.Generic;
using WinTempCleaner.Core.Cleaning;

namespace WinTempCleaner.Core.AiClean;

/// <summary>
/// Public compatibility facade for AI Clean callers. All volume-root normalization,
/// containment and directory filtering now lives in the neutral
/// <see cref="VolumeScopePolicy"/> so the planner, cleaner and AI Clean share one policy
/// without a Cleaning/Services -> AiClean dependency.
/// </summary>
public static class VolumeScopeFilter
{
    /// <inheritdoc cref="VolumeScopePolicy.TryNormalizeVolumeRoot"/>
    public static bool TryNormalizeVolumeRoot(string? volumeRoot, out string normalizedRoot) =>
        VolumeScopePolicy.TryNormalizeVolumeRoot(volumeRoot, out normalizedRoot);

    /// <inheritdoc cref="VolumeScopePolicy.IsPathOnVolume"/>
    public static bool IsPathOnVolume(string? path, string? volumeRoot) =>
        VolumeScopePolicy.IsPathOnVolume(path, volumeRoot);

    /// <inheritdoc cref="VolumeScopePolicy.FilterDirectoriesForVolume"/>
    public static List<string> FilterDirectoriesForVolume(IEnumerable<string>? directories, string? volumeRoot) =>
        VolumeScopePolicy.FilterDirectoriesForVolume(directories, volumeRoot);

    /// <inheritdoc cref="VolumeScopePolicy.IsPathInsideAnyRoot"/>
    public static bool IsPathInsideAnyRoot(string? candidatePath, IEnumerable<string>? allowedRoots) =>
        VolumeScopePolicy.IsPathInsideAnyRoot(candidatePath, allowedRoots);
}
