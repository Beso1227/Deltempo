using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace WinTempCleaner.Core.AiClean;

/// <summary>
/// Aggregate-only input for the optional AI narrator. No file paths, file names,
/// usernames, or raw directory listings are ever added here.
/// </summary>
public sealed class AiCleanDigest
{
    public string DriveType { get; init; } = string.Empty;
    public string FileSystem { get; init; } = string.Empty;
    public long TotalBytes { get; init; }
    public long FreeBytes { get; init; }
    public bool SafetyShieldEnabled { get; init; }
    public bool SendToRecycleBin { get; init; }
    public IReadOnlyList<AiCleanDigestScope> Scopes { get; init; } = Array.Empty<AiCleanDigestScope>();
}

public sealed record AiCleanDigestScope(
    string ScopeId,
    string Name,
    string Category,
    long DiscoveredBytes,
    int DiscoveredCount,
    long EligibleBytes,
    int EligibleCount,
    long ProtectedBytes,
    long ReviewRequiredBytes);

public static class AiCleanDigestBuilder
{
    private static readonly JsonSerializerOptions PromptJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static AiCleanDigest Build(AiCleanScanResult scan)
    {
        ArgumentNullException.ThrowIfNull(scan);

        return new AiCleanDigest
        {
            DriveType = scan.Drive.DriveType.ToString(),
            FileSystem = scan.Drive.FileSystem,
            TotalBytes = scan.Drive.TotalBytes,
            FreeBytes = scan.Drive.FreeBytes,
            SafetyShieldEnabled = scan.SafetyShieldEnabled,
            SendToRecycleBin = scan.SendToRecycleBin,
            Scopes = scan.Scopes
                .OrderBy(s => s.ScopeId, StringComparer.OrdinalIgnoreCase)
                .Select(s => new AiCleanDigestScope(
                    s.ScopeId,
                    s.Name,
                    s.Category,
                    s.DiscoveredBytes,
                    s.DiscoveredCount,
                    s.EligibleBytes,
                    s.EligibleCount,
                    s.ProtectedBytes,
                    s.ReviewRequiredBytes))
                .ToArray()
        };
    }

    public static string SerializeForPrompt(AiCleanDigest digest)
    {
        ArgumentNullException.ThrowIfNull(digest);
        return JsonSerializer.Serialize(digest, PromptJsonOptions);
    }

    public static IReadOnlyList<string> AllowedScopeIds(AiCleanDigest digest)
    {
        ArgumentNullException.ThrowIfNull(digest);
        return digest.Scopes.Select(s => s.ScopeId).ToArray();
    }
}
