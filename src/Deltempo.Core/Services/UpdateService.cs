using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Core.Update;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

public class ReleaseInfo
{
    public string TagName { get; set; } = string.Empty;
    public string ReleaseName { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public bool IsNewer { get; set; }
    public string VersionString { get; set; } = "1.0.0";
    public bool CheckSucceeded { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string StatusMessage { get; set; } = string.Empty;
    public string ChecksumUrl { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public string? ManifestUrl { get; set; }
    public string? ManifestKeyId { get; set; }
}

/// <summary>Immutable description of the published console CLI release artifact.</summary>
public sealed record CliReleaseAsset(string DownloadUrl, string Sha256, long SizeBytes, string TagName);

public static class UpdateService
{
    private const string RepoOwner = "Beso1227";
    private const string RepoName = "Deltempo";

    private static readonly HttpClient ApiHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    private static readonly HttpClient DownloadHttpClient = new()
    {
        Timeout = TimeSpan.FromMinutes(15)
    };

    static UpdateService()
    {
        ApiHttpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Deltempo-Updater", "1.0"));
        ApiHttpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github.v3+json"));

        DownloadHttpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Deltempo-Downloader", "1.0"));
    }

    private const int MaxMetadataResponseBytes = 16 * 1024 * 1024;

    /// <summary>
    /// Reads a metadata/manifest response body with a hard byte cap. Release JSON,
    /// checksums and the signed manifest are all small; anything past the cap is a
    /// substitution or malfunction, and must fail before allocation-before-validation
    /// can exhaust the (elevated) process. Mirrors UpdateDownloader's bounded reads.
    /// </summary>
    /// <summary>
    /// ApiHttpClient follows redirects automatically, unlike the artifact downloader
    /// which validates every hop. Integrity METADATA (checksums, signed manifest) must
    /// not enjoy a weaker policy than the artifact it describes: after an automatic
    /// redirect, the final URI must still be an allowlisted GitHub host (or the
    /// project's own Pages host used by the checksum-manifest fallback).
    /// </summary>
    private static void EnsureMetadataRedirectAllowed(HttpResponseMessage response, string requestedUrl)
    {
        Uri? finalUri = response.RequestMessage?.RequestUri;
        if (finalUri == null ||
            string.Equals(finalUri.AbsoluteUri, requestedUrl, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (UpdateSecurityValidator.IsValidRedirectTarget(finalUri, out _) ||
            (finalUri.Scheme == Uri.UriSchemeHttps &&
             finalUri.Host.Equals("beso1227.github.io", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        throw new SecurityException(
            $"Update metadata redirect rejected: final host '{finalUri.Host}' is not an allowlisted GitHub host.");
    }

    private static async Task<string> ReadBoundedStringAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using Stream stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxMetadataResponseBytes)
            {
                throw new InvalidOperationException(
                    "The update server response exceeded the maximum allowed size.");
            }
            buffer.Write(chunk, 0, read);
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    public static Version CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);

    public static Version NormalizeVersion(Version v)
    {
        ArgumentNullException.ThrowIfNull(v);
        return new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));
    }

    public static Version ParseReleaseVersion(string tagName)
    {
        var cleanTag = Regex.Replace(tagName, @"^[^\d]*", "");
        if (Version.TryParse(cleanTag, out var parsedVer))
        {
            return NormalizeVersion(parsedVer);
        }

        var parts = cleanTag.Split('.');
        if (parts.Length >= 2)
        {
            var majMatch = Regex.Match(parts[0], @"^\d+");
            var minMatch = Regex.Match(parts[1], @"^\d+");
            if (majMatch.Success && minMatch.Success &&
                int.TryParse(majMatch.Value, out var maj) &&
                int.TryParse(minMatch.Value, out var min))
            {
                int build = 0;
                if (parts.Length >= 3)
                {
                    var buildMatch = Regex.Match(parts[2], @"^\d+");
                    if (buildMatch.Success && int.TryParse(buildMatch.Value, out var b))
                    {
                        build = b;
                    }
                }
                return new Version(maj, min, build);
            }
        }

        return new Version(1, 0, 0);
    }

    /// <summary>
    /// Parses the SHA-256 hash for a specified target filename from sha256sum-formatted content.
    /// </summary>
    public static string ParseSha256FromChecksums(string checksumsContent, string targetFileName)
    {
        if (string.IsNullOrWhiteSpace(checksumsContent) || string.IsNullOrWhiteSpace(targetFileName))
            return string.Empty;

        using var reader = new StringReader(checksumsContent);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#'))
                continue;

            var tokens = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length >= 2)
            {
                string hash = tokens[0].Trim();
                string file = tokens[1].Trim().TrimStart('*');
                if (file.Equals(targetFileName, StringComparison.OrdinalIgnoreCase) && hash.Length == 64)
                {
                    return hash.ToLowerInvariant();
                }
            }
        }
        return string.Empty;
    }

    /// <summary>
    /// The checksum gate of the no-manifest update branch (called from
    /// DownloadAndApplyUpdateAsync before any download). Fail closed: without a signed
    /// manifest, the branch must hold a SHA-256 obtained from the release's published
    /// checksums. Previously a release listing no checksum asset at all was allowed
    /// through, and the staged artifact was then verified against its OWN hash
    /// (journal.ExpectedSha256 = actualSha) - a check that always passes. Publisher-only
    /// verification (CN match, no thumbprint pin) is not an integrity binding, so the
    /// no-hash case is refused outright.
    /// Internal so the parity/security suite can prove all branches without
    /// touching the network.
    /// </summary>
    internal static void EnsurePublishedChecksumAvailable(
        string? releaseChecksumUrl,
        string? expectedSha256,
        string? manifestUrl)
    {
        // The manifest branch binds its own SHA-256 inside the signed payload and is
        // verified elsewhere; this gate does not apply to it.
        if (!string.IsNullOrWhiteSpace(manifestUrl))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(expectedSha256))
        {
            throw new SecurityException(
                "No signed manifest and no published SHA-256 hash for this artifact: the integrity " +
                "check cannot run against an external value, so the update is rejected (fail closed) " +
                "rather than verified against the downloaded file's own hash / publisher identity alone.");
        }
    }

    /// <summary>
    /// Checks for a new official release on GitHub Releases.
    /// Supports both Stable (releases/latest) and Pre-Release (releases) channels.
    /// </summary>
    public static async Task<ReleaseInfo?> CheckForUpdatesAsync(bool includePrereleases = false, CancellationToken ct = default)
    {
        try
        {
            if (includePrereleases)
            {
                string url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases?per_page=10";
                using var response = await ApiHttpClient.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode)
                {
                    return new ReleaseInfo { CheckSucceeded = false, StatusMessage = "Could not reach GitHub Releases server." };
                }

                string json = await ReadBoundedStringAsync(response, ct);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
                {
                    return new ReleaseInfo { CheckSucceeded = true, IsNewer = false, StatusMessage = "No releases found on repository." };
                }

                ReleaseInfo? bestRelease = null;
                Version currentVer = NormalizeVersion(CurrentVersion);
                Version bestVersion = currentVer;

                foreach (var rel in doc.RootElement.EnumerateArray())
                {
                    if (rel.TryGetProperty("draft", out var draftEl) && draftEl.GetBoolean())
                        continue;

                    string tag = rel.TryGetProperty("tag_name", out var tEl) ? tEl.GetString() ?? "" : "";
                    var ver = ParseReleaseVersion(tag);
                    if (ver > bestVersion)
                    {
                        string rName = rel.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                        string body = rel.TryGetProperty("body", out var bEl) ? bEl.GetString() ?? "" : "";
                        string pubStr = rel.TryGetProperty("published_at", out var pEl) ? pEl.GetString() ?? "" : "";
                        DateTime.TryParse(pubStr, out var pubDate);

                        string dlUrl = "";
                        string chkUrl = "";
                        string? manifestUrl = null;
                        long sBytes = 0;
                        string selectedAssetName = "";
                        if (rel.TryGetProperty("assets", out var aEl) && aEl.ValueKind == JsonValueKind.Array)
                        {
                            var selection = SelectGuiUpdateAsset(aEl, RuntimeInformation.ProcessArchitecture);
                            dlUrl = selection.DownloadUrl;
                            manifestUrl = selection.ManifestUrl;
                            sBytes = selection.SizeBytes;
                            selectedAssetName = selection.AssetName;
                            foreach (var asset in aEl.EnumerateArray())
                            {
                                string aName = asset.TryGetProperty("name", out var anEl) ? anEl.GetString() ?? "" : "";
                                if (aName.Equals("checksums.sha256", StringComparison.OrdinalIgnoreCase))
                                {
                                    chkUrl = asset.TryGetProperty("browser_download_url", out var cEl) ? cEl.GetString() ?? "" : "";
                                }
                            }
                        }

                        string parsedSha = "";
                        if (!string.IsNullOrEmpty(chkUrl))
                        {
                            try
                            {
                                using var cResp = await ApiHttpClient.GetAsync(chkUrl, ct);
                                EnsureMetadataRedirectAllowed(cResp, chkUrl);
                                if (cResp.IsSuccessStatusCode)
                                {
                                    string cText = await ReadBoundedStringAsync(cResp, ct);
                                    parsedSha = ParseSha256FromChecksums(cText,
                                        string.IsNullOrEmpty(selectedAssetName) ? "Deltempo.exe" : selectedAssetName);
                                    if (string.IsNullOrEmpty(parsedSha))
                                        parsedSha = ParseSha256FromChecksums(cText, "WinTempCleaner.exe");
                                }
                            }
                            catch { }
                        }

                        bestVersion = ver;
                        bestRelease = new ReleaseInfo
                        {
                            CheckSucceeded = true,
                            TagName = tag,
                            ReleaseName = string.IsNullOrWhiteSpace(rName) ? tag : rName,
                            Body = body,
                            DownloadUrl = dlUrl,
                            ChecksumUrl = chkUrl,
                            ManifestUrl = string.IsNullOrEmpty(manifestUrl) ? null : manifestUrl,
                            Sha256 = parsedSha,
                            FileSizeBytes = sBytes,
                            IsNewer = true,
                            VersionString = Regex.Replace(tag, @"^[^\d]*", ""),
                            PublishedAt = pubDate,
                            StatusMessage = $"New release {tag} available."
                        };
                    }
                }

                if (bestRelease != null)
                {
                    return bestRelease;
                }

                return new ReleaseInfo
                {
                    CheckSucceeded = true,
                    IsNewer = false,
                    StatusMessage = "Running the latest release."
                };
            }
            else
            {
                string url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
                using var response = await ApiHttpClient.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode)
                {
                    return new ReleaseInfo { CheckSucceeded = false, StatusMessage = "Could not reach GitHub Releases server." };
                }

                string json = await ReadBoundedStringAsync(response, ct);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                string tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
                string releaseName = root.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? "" : "";
                string body = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? "" : "";

                string publishedAtStr = root.TryGetProperty("published_at", out var pubEl) ? pubEl.GetString() ?? "" : "";
                DateTime.TryParse(publishedAtStr, out var publishedAt);

                string downloadUrl = "";
                string checksumUrl = "";
                string? manifestUrl = null;
                long sizeBytes = 0;
                string selectedAssetName = "";

                if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
                {
                    var selection = SelectGuiUpdateAsset(assetsEl, RuntimeInformation.ProcessArchitecture);
                    downloadUrl = selection.DownloadUrl;
                    manifestUrl = selection.ManifestUrl;
                    sizeBytes = selection.SizeBytes;
                    selectedAssetName = selection.AssetName;
                    foreach (var asset in assetsEl.EnumerateArray())
                    {
                        string name = asset.TryGetProperty("name", out var anEl) ? anEl.GetString() ?? "" : "";
                        if (name.Equals("checksums.sha256", StringComparison.OrdinalIgnoreCase))
                        {
                            checksumUrl = asset.TryGetProperty("browser_download_url", out var cEl) ? cEl.GetString() ?? "" : "";
                        }
                    }
                }

                string parsedSha = "";
                if (!string.IsNullOrEmpty(checksumUrl))
                {
                    try
                    {
                        using var cResp = await ApiHttpClient.GetAsync(checksumUrl, ct);
                        EnsureMetadataRedirectAllowed(cResp, checksumUrl);
                        if (cResp.IsSuccessStatusCode)
                        {
                            string cText = await ReadBoundedStringAsync(cResp, ct);
                            parsedSha = ParseSha256FromChecksums(cText,
                                string.IsNullOrEmpty(selectedAssetName) ? "Deltempo.exe" : selectedAssetName);
                            if (string.IsNullOrEmpty(parsedSha))
                                parsedSha = ParseSha256FromChecksums(cText, "WinTempCleaner.exe");
                        }
                    }
                    catch { }
                }

                var remoteVer = ParseReleaseVersion(tagName);
                bool isNewer = remoteVer > NormalizeVersion(CurrentVersion);
                var cleanTag = Regex.Replace(tagName, @"^[^\d]*", "");

                return new ReleaseInfo
                {
                    CheckSucceeded = true,
                    TagName = tagName,
                    ReleaseName = string.IsNullOrWhiteSpace(releaseName) ? tagName : releaseName,
                    Body = body,
                    DownloadUrl = downloadUrl,
                    ChecksumUrl = checksumUrl,
                    ManifestUrl = string.IsNullOrEmpty(manifestUrl) ? null : manifestUrl,
                    Sha256 = parsedSha,
                    FileSizeBytes = sizeBytes,
                    IsNewer = isNewer,
                    VersionString = cleanTag,
                    PublishedAt = publishedAt,
                    StatusMessage = isNewer ? $"New release {tagName} available." : "Running the latest release."
                };
            }
        }
        catch (Exception ex)
        {
            return new ReleaseInfo { CheckSucceeded = false, StatusMessage = ex.Message };
        }
    }

    /// <summary>
    /// Bootstrap copy of the checksum manifest, mirroring the trust anchor documented in
    /// docs/RELEASE_ENGINEERING.md and implemented by the one-line installer: the release asset is
    /// authoritative, the published Pages copy is the fallback for releases that predate it.
    /// </summary>
    internal const string ChecksumManifestFallbackUrl = "https://beso1227.github.io/Deltempo/checksums.sha256";

    internal readonly record struct GuiAssetSelection(string DownloadUrl, string? ManifestUrl, long SizeBytes, string AssetName);

    internal static string PreferredGuiAssetName(Architecture arch) =>
        arch == Architecture.Arm64 ? "Deltempo-arm64.exe" : "Deltempo.exe";

    internal static string PreferredCliAssetName(Architecture arch) =>
        arch == Architecture.Arm64 ? "deltempo_cli-arm64.exe" : CliProvisioningService.CliFileName;

    /// <summary>
    /// Picks the GUI update asset for the running architecture. The preferred-arch
    /// asset wins; the legacy WinTempCleaner.exe name is only a fallback when no
    /// preferred asset exists. There is deliberately NO cross-architecture fallback:
    /// an x64 binary cannot run on Arm64 (and vice versa) as a native install.
    /// The signed manifest is x64-only today (the pipeline signs Deltempo.exe), so
    /// on Arm64 it is not selected and the checksums branch carries the update.
    /// Internal for tests.
    /// </summary>
    internal static GuiAssetSelection SelectGuiUpdateAsset(JsonElement assetsArray, Architecture arch)
    {
        string preferred = PreferredGuiAssetName(arch);
        string? downloadUrl = null;
        string assetName = string.Empty;
        long sizeBytes = 0;
        string? legacyUrl = null;
        string legacyName = string.Empty;
        long legacySize = 0;
        string? manifestUrl = null;

        foreach (var asset in assetsArray.EnumerateArray())
        {
            string name = asset.TryGetProperty("name", out var anEl) ? anEl.GetString() ?? string.Empty : string.Empty;
            if (name.Equals(preferred, StringComparison.OrdinalIgnoreCase))
            {
                downloadUrl = asset.TryGetProperty("browser_download_url", out var dlEl) ? dlEl.GetString() ?? string.Empty : string.Empty;
                sizeBytes = asset.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out long parsed) ? parsed : 0;
                assetName = name;
            }
            else if (name.Equals("WinTempCleaner.exe", StringComparison.OrdinalIgnoreCase))
            {
                legacyUrl = asset.TryGetProperty("browser_download_url", out var dlEl) ? dlEl.GetString() ?? string.Empty : string.Empty;
                legacySize = asset.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out long parsed) ? parsed : 0;
                legacyName = name;
            }
            else if (arch != Architecture.Arm64 &&
                     name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                     (name.Contains("manifest", StringComparison.OrdinalIgnoreCase) ||
                      name.Contains("update", StringComparison.OrdinalIgnoreCase)))
            {
                manifestUrl = asset.TryGetProperty("browser_download_url", out var mEl) ? mEl.GetString() ?? string.Empty : string.Empty;
            }
        }

        return downloadUrl != null
            ? new GuiAssetSelection(downloadUrl, manifestUrl, sizeBytes, assetName)
            : new GuiAssetSelection(legacyUrl ?? string.Empty, manifestUrl, legacySize, legacyName);
    }

    /// <summary>
    /// Picks the checksum manifest to trust: the release asset when the release publishes one,
    /// otherwise the published fallback.
    /// </summary>
    internal static string SelectChecksumManifestUrl(string? releaseAssetUrl) =>
        !string.IsNullOrWhiteSpace(releaseAssetUrl) ? releaseAssetUrl : ChecksumManifestFallbackUrl;

    /// <summary>
    /// Resolves the console CLI companion from the latest published release together with its
    /// expected SHA-256 digest.
    /// </summary>
    /// <remarks>
    /// The digest is mandatory. When the release does not publish an entry for the CLI artifact,
    /// this returns <c>null</c> so the caller refuses to stage an unverified binary rather than
    /// silently downgrading integrity checking — the same trust anchor the one-line installer uses.
    /// </remarks>
    public static async Task<CliReleaseAsset?> ResolveLatestCliAssetAsync(CancellationToken ct = default)
    {
        try
        {
            string url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
            using var response = await ApiHttpClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return null;

            string json = await ReadBoundedStringAsync(response, ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
            string cliUrl = "";
            string checksumUrl = "";
            long sizeBytes = 0;

            string preferredCliName = PreferredCliAssetName(RuntimeInformation.ProcessArchitecture);
            string selectedCliName = string.Empty;
            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string assetName = asset.TryGetProperty("name", out var anEl) ? anEl.GetString() ?? "" : "";
                    bool isPreferred = assetName.Equals(preferredCliName, StringComparison.OrdinalIgnoreCase);
                    bool isFallback = assetName.Equals(CliProvisioningService.CliFileName, StringComparison.OrdinalIgnoreCase);
                    if (isPreferred || (isFallback && string.IsNullOrEmpty(cliUrl)))
                    {
                        cliUrl = asset.TryGetProperty("browser_download_url", out var dlEl) ? dlEl.GetString() ?? "" : "";
                        sizeBytes = asset.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out long parsedSize)
                            ? parsedSize
                            : 0;
                        selectedCliName = assetName;
                    }
                    else if (assetName.Equals("checksums.sha256", StringComparison.OrdinalIgnoreCase))
                    {
                        checksumUrl = asset.TryGetProperty("browser_download_url", out var cEl) ? cEl.GetString() ?? "" : "";
                    }
                }
            }

            if (string.IsNullOrEmpty(selectedCliName))
            {
                selectedCliName = preferredCliName;
            }

            if (string.IsNullOrEmpty(cliUrl)) return null;

            // Same trust anchor the one-line installer uses: the release asset is authoritative,
            // the published Pages copy is the bootstrap fallback. Both are fixed HTTPS endpoints
            // under the project's own control, so neither carries attacker-influenced input; the
            // digest is still verified before anything is staged.
            string manifestUrl = SelectChecksumManifestUrl(checksumUrl);

            string manifest;
            using (var cResp = await ApiHttpClient.GetAsync(manifestUrl, ct))
            {
                EnsureMetadataRedirectAllowed(cResp, manifestUrl);
                if (!cResp.IsSuccessStatusCode) return null;
                manifest = await ReadBoundedStringAsync(cResp, ct);
            }

            string sha = ParseSha256FromChecksums(manifest, selectedCliName);
            if (string.IsNullOrEmpty(sha))
            {
                Trace.WriteLine(
                    $"[Deltempo] Checksum manifest at {manifestUrl} has no entry for " +
                    $"{selectedCliName}; refusing to stage an unverified binary.");
                return null;
            }

            return new CliReleaseAsset(cliUrl, sha, sizeBytes, tagName);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] CLI asset resolution suppressed: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Downloads and applies the new official release using atomic staging and hot-swap replacement.
    ///
    /// Mandatory validation order (fail-closed at every stage):
    ///   1. Download URL passes strict host/path/redirect validation.
    ///   2. If a manifest URL is known, the manifest is fetched and its ECDSA P-256 signature
    ///      is verified against a provisioned trusted key. No keys configured = fail closed.
    ///   3. The manifest binds the artifact: version, filename, size, SHA-256, download URL all match.
    ///   4. Download is streamed with a hard maximum-size limit and cancellation support.
    ///   5. Downloaded bytes are verified against the manifest's expected SHA-256 and size
    ///      (never against itself).
    ///   6. PE structure and architecture are validated.
    ///   7. Authenticode signature is verified against the intended publisher identity.
    ///   8. Staging directory uses restrictive Windows ACLs and reparse-point protection.
    ///   9. The updater helper is never launched until all validations succeed.
    /// </summary>
    public static async Task DownloadAndApplyUpdateAsync(
        string downloadUrl,
        IProgress<double> progress,
        string? expectedSha256 = null,
        string? manifestUrl = null,
        string? manifestKeyId = null,
        string? releaseChecksumUrl = null,
        string? expectedVersionTag = null,
        CancellationToken ct = default)
    {
        // 0. Mutual Exclusion: Acquire cross-process update lock
        using var updateLock = PatchInstallationLock.TryAcquire(TimeSpan.FromSeconds(5));
        if (!updateLock.HasLock)
        {
            throw new InvalidOperationException("Another Deltempo update operation is currently in progress. Please wait for it to finish.");
        }

        // 1. Strict Host & Protocol Security Assertion (Anti-SSRF / Anti-Tamper) — initial URL.
        if (!UpdateSecurityValidator.IsValidDownloadUrl(downloadUrl, out string urlReason))
        {
            throw new SecurityException($"Security violation: {urlReason}");
        }

        // 1.1 Fail closed on a missing published checksum. A release that ADVERTISES a
        // `checksums.sha256` asset is promising an integrity digest; if it cannot be
        // fetched or parsed (network error, malformed row), arriving here without a
        // known good hash must REJECT the update rather than silently degrade to
        // Authenticode-only. A release with NO checksum asset stands as before:
        // Authenticode + HTTPS + size checks remain its defense layers.
        EnsurePublishedChecksumAvailable(releaseChecksumUrl, expectedSha256, manifestUrl);

        // 1.2 Fallback-branch anti-downgrade. The manifest branch performs its own
        // version check against the signed manifest below; when no manifest is
        // present the caller's known release tag is the only version evidence, and
        // it must still refuse anything not newer than the running version.
        if (string.IsNullOrWhiteSpace(manifestUrl) && !string.IsNullOrWhiteSpace(expectedVersionTag))
        {
            Version releaseVersion = NormalizeVersion(ParseReleaseVersion(expectedVersionTag));
            if (releaseVersion <= NormalizeVersion(CurrentVersion))
            {
                throw new SecurityException(
                    $"Refusing update: version '{expectedVersionTag}' is not newer than the running version {CurrentVersion}.");
            }
        }

        // 2. If a manifest is provided, authenticate it before trusting any hash or URL.
        string? manifestExpectedSha256 = expectedSha256;
        long? manifestExpectedSize = null;
        string? manifestVersion = null;
        string? manifestArtifactName = null;

        if (!string.IsNullOrWhiteSpace(manifestUrl))
        {
            if (!UpdateSecurityValidator.IsValidManifestUrl(manifestUrl, out string manifestUrlReason))
            {
                throw new SecurityException($"Security violation: manifest URL rejected — {manifestUrlReason}");
            }

            string manifestJson;
            using (var manifestResp = await ApiHttpClient.GetAsync(manifestUrl, ct))
            {
                EnsureMetadataRedirectAllowed(manifestResp, manifestUrl);
                if (!manifestResp.IsSuccessStatusCode)
                {
                    throw new SecurityException($"Failed to fetch update manifest: HTTP {(int)manifestResp.StatusCode}.");
                }
                manifestJson = await ReadBoundedStringAsync(manifestResp, ct);
            }

            // Fail closed if no trusted key is configured.
            var (manifest, manifestError) = ManifestSignatureVerifier.VerifyManifestJson(manifestJson);
            if (manifest == null)
            {
                throw new SecurityException($"Manifest authentication failed: {manifestError}");
            }

            // Key identifier must match the expected one (if caller specified one).
            if (!string.IsNullOrWhiteSpace(manifestKeyId) &&
                !manifest.KeyId.Equals(manifestKeyId, StringComparison.OrdinalIgnoreCase))
            {
                throw new SecurityException($"Manifest key id mismatch: expected '{manifestKeyId}', manifest signed with '{manifest.KeyId}'.");
            }

            // Manifest binds the artifact identity — reject version confusion / downgrade.
            var current = NormalizeVersion(CurrentVersion);
            var manifestVer = ParseReleaseVersion(manifest.Version);
            if (manifestVer <= current)
            {
                throw new SecurityException($"Manifest version {manifest.Version} is not newer than current {current}.");
            }

            var artifact = manifest.Artifact
                ?? throw new SecurityException("Manifest does not describe an artifact.");

            // Manifest download URL must match the actual download URL.
            if (!artifact.DownloadUrl.Equals(downloadUrl, StringComparison.OrdinalIgnoreCase))
            {
                throw new SecurityException("Manifest download URL does not match the requested download URL.");
            }

            manifestExpectedSha256 = artifact.Sha256;
            manifestExpectedSize = artifact.SizeBytes;
            manifestVersion = manifest.Version;
            manifestArtifactName = artifact.Name;
        }

        // 3. Create transaction journal
        string txId = Guid.NewGuid().ToString("N");
        string currentExePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "";
        if (string.IsNullOrEmpty(currentExePath) ||
            !File.Exists(currentExePath) ||
            Path.GetFileName(currentExePath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) ||
            !currentExePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            string deltempoExe = Path.Combine(AppContext.BaseDirectory, "Deltempo.exe");
            string winTempCleanerExe = Path.Combine(AppContext.BaseDirectory, "WinTempCleaner.exe");
            currentExePath = File.Exists(deltempoExe) ? deltempoExe :
                             File.Exists(winTempCleanerExe) ? winTempCleanerExe : deltempoExe;
        }

        string updatesRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Deltempo", "Updates");
        string updatesDir = Path.Combine(updatesRoot, txId);
        string stagedDir = Path.Combine(updatesDir, "staged");

        // Lock the store root BEFORE creating the transaction directory: with the
        // default inherited ACL a medium-integrity process could create its own
        // transaction directory (with a forged journal) under Updates/.
        Directory.CreateDirectory(updatesRoot);
        SetRestrictedStagingAcl(updatesRoot);
        Directory.CreateDirectory(updatesDir);
        SetRestrictedStagingAcl(updatesDir);
        Directory.CreateDirectory(stagedDir);
        SetRestrictedStagingAcl(stagedDir);

        var journal = new TransactionJournal
        {
            TransactionId = txId,
            Channel = "release",
            Version = manifestVersion ?? CurrentVersion.ToString(3),
            TargetPath = currentExePath,
            BackupPath = Path.Combine(updatesDir, "Deltempo.previous.exe"),
            ExpectedSha256 = manifestExpectedSha256 ?? expectedSha256 ?? "",
            ExpectedSizeBytes = manifestExpectedSize ?? 0,
            HealthNonce = Guid.NewGuid().ToString("N"),
            CallerPid = Environment.ProcessId
        };
        journal.Save();

        try
        {
            // 4. Download to transaction staging directory — enforced max size + cancellation.
            string artifactName = manifestArtifactName ?? Path.GetFileName(currentExePath);
            // The expected hash is always an EXTERNAL value: the signed manifest's, or
            // (no-manifest branch) the caller-supplied published checksum. The checksum
            // gate above guarantees one of them is non-empty, so the download and the
            // staged verification bind to that value - never to the file's own hash.
            string expectedSha256External = manifestExpectedSha256 ?? expectedSha256 ?? string.Empty;
            var (stagedPath, _, fileSize) = await UpdateDownloader.DownloadAsync(
                downloadUrl, stagedDir, artifactName,
                expectedSha256External, manifestExpectedSize ?? 0, progress, ct);

            journal.StagedPath = stagedPath;
            journal.ExpectedSha256 = expectedSha256External;
            journal.ExpectedSizeBytes = manifestExpectedSize ?? fileSize;
            journal.TransitionTo(TransactionState.Downloaded);

            // 5. Verify staged binary against external MANIFEST/checksum values (not against itself).
            var fi = new FileInfo(stagedPath);
            if (!PatchIntegrityVerifier.VerifyStagedArtifact(
                    stagedPath,
                    expectedSha256External,
                    manifestExpectedSize ?? 0,
                    out string integrityError))
            {
                throw new SecurityException($"Update integrity verification failed: {integrityError}");
            }

            // 6. Authenticode publisher verification — reject unexpected or expired publishers.
            string? effectivePin = PinnedThumbprintOverrideForTests ??
                (string.IsNullOrWhiteSpace(PinnedPublisherThumbprint) ? null : PinnedPublisherThumbprint);
            if (!PatchIntegrityVerifier.TryVerifyAuthenticode(stagedPath, out string publisherSubject, out string signerThumbprint, effectivePin))
            {
                throw new SecurityException("Update binary is not signed with a trusted publisher identity.");
            }

            // Publisher identity policy: only the Deltempo publisher is trusted.
            if (!IsTrustedPublisher(publisherSubject))
            {
                throw new SecurityException($"Update binary signed by untrusted publisher: {publisherSubject}");
            }

            // Exact-certificate pinning (when configured): the CN check above trusts any
            // chain-valid certificate NAMED Deltempo; the pin trusts only OUR certificate.
            // (Defense in depth: the verifier already used the pin to waive the OS chain
            // requirement for our self-signed cert; this check rejects chain-valid but
            // wrong-certificate signers the verifier's chain path accepted.)
            if (!PublisherThumbprintMatches(signerThumbprint, effectivePin))
            {
                throw new SecurityException("Update binary signer thumbprint does not match the pinned Deltempo publisher certificate.");
            }

            journal.TransitionTo(TransactionState.DownloadVerified);
            journal.TransitionTo(TransactionState.Staged);
            journal.TransitionTo(TransactionState.StageVerified);

            // 7. Persist journal and launch isolated updater helper outside of target binary.
            journal.Save();

            string updaterPath = Path.Combine(updatesDir, "DeltempoUpdater.exe");
            File.Copy(currentExePath, updaterPath, overwrite: true);

            string currentDir = Path.GetDirectoryName(currentExePath) ?? AppContext.BaseDirectory;
            string baseName = Path.GetFileNameWithoutExtension(currentExePath);

            // If runtimeconfig exists, this is a non-single-file deployment: copy dependencies so updater host can execute
            string runtimeConfig = Path.Combine(currentDir, $"{baseName}.runtimeconfig.json");
            if (File.Exists(runtimeConfig))
            {
                try
                {
                    File.Copy(runtimeConfig, Path.Combine(updatesDir, "DeltempoUpdater.runtimeconfig.json"), overwrite: true);
                    string depsJson = Path.Combine(currentDir, $"{baseName}.deps.json");
                    if (File.Exists(depsJson))
                    {
                        File.Copy(depsJson, Path.Combine(updatesDir, "DeltempoUpdater.deps.json"), overwrite: true);
                    }
                    foreach (var dll in Directory.GetFiles(currentDir, "*.dll"))
                    {
                        try { File.Copy(dll, Path.Combine(updatesDir, Path.GetFileName(dll)), overwrite: true); } catch { }
                    }
                }
                catch { }
            }

            var psi = new ProcessStartInfo
            {
                FileName = updaterPath,
                Arguments = $"--update {txId}",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = updatesDir
            };

            // 8. Clean shutdown & exit to release file locks on currentExePath.
            // Only reached if every validation above succeeded.
            Process.Start(psi);

            if (Application.Current != null)
            {
                Application.Current.Dispatcher.Invoke(() =>
                {
                    Application.Current.Shutdown();
                });
            }
            Environment.Exit(0);
        }
        catch
        {
            journal.TransitionTo(TransactionState.Failed);
            try
            {
                if (Directory.Exists(stagedDir) && !TreeContainsReparsePoint(stagedDir))
                    Directory.Delete(stagedDir, true);
            }
            catch { }
            throw;
        }
    }

    /// <summary>
    /// Sets restrictive Windows ACLs on the update store so that only SYSTEM and
    /// Administrators can access it. Prevents staging-directory substitution attacks.
    /// The current user's SID is deliberately NOT granted: Deltempo always runs
    /// elevated (requireAdministrator), and a same-account medium-integrity process
    /// shares that SID - granting it let standard-token code plant or rewrite the
    /// transaction journal that elevated startup recovery trusts. Administrators-group
    /// access covers the elevated process; medium tokens get nothing.
    /// Fails closed: if ACLs cannot be set, the directory is treated as unusable.
    /// </summary>
    private static void SetRestrictedStagingAcl(string directoryPath)
    {
        try
        {
            var dirInfo = new DirectoryInfo(directoryPath);
            var security = dirInfo.GetAccessControl();
            security.SetAccessRuleProtection(true, false); // Disable inheritance, keep existing

            // Remove all existing rules to start clean.
            foreach (var rule in security.GetAccessRules(true, true, typeof(System.Security.Principal.NTAccount)))
            {
                security.RemoveAccessRule((System.Security.AccessControl.FileSystemAccessRule)rule);
            }

            security.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                "BUILTIN\\Administrators",
                System.Security.AccessControl.FileSystemRights.FullControl,
                System.Security.AccessControl.AccessControlType.Allow));

            security.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                "SYSTEM",
                System.Security.AccessControl.FileSystemRights.FullControl,
                System.Security.AccessControl.AccessControlType.Allow));

            dirInfo.SetAccessControl(security);
        }
        catch
        {
            // If we cannot restrict the ACL, fail closed by not continuing.
            // The caller should treat this as a security failure.
            throw new SecurityException("Unable to apply restrictive ACLs to update staging directory.");
        }
    }

    /// <summary>
    /// Pinned Authenticode signer thumbprint (hex fingerprint of the release
    /// signing certificate in the SIGNING_CERTIFICATE_PFX repo secret). The cert is
    /// self-signed (CN=Deltempo, issued 2026-12-12, expires 2036): OS chain trust can
    /// never validate it, so the pin IS the anchor - PatchIntegrityVerifier waives the
    /// chain requirement only for this exact thumbprint (signature + EKU still enforced).
    /// Rotation: issue a new cert, update the secret, pin the new thumbprint here in
    /// the release that first ships binaries signed with it (clients reject the new
    /// signer until they update - ship the pin one release ahead of the rotation).
    /// Note: the pinned fingerprint uses the certificate's legacy fingerprint
    /// hash (see PatchIntegrityVerifier); migrating the pin to a SHA-256 cert
    /// hash requires the fingerprint value from the PFX holder and a
    /// coordinated client+signer rollout - tracked via the DevSkim DS126858
    /// suppressions at the two fingerprint uses in PatchIntegrityVerifier.
    /// </summary>
    internal const string PinnedPublisherThumbprint = "8A4D876C9E16931A49B641A385B2E0D95D183A71";

    /// <summary>Test seam for the pinned thumbprint. Production code never sets it.</summary>
    internal static string? PinnedThumbprintOverrideForTests;

    /// <summary>
    /// True when the signer thumbprint matches the pin. An empty pin means pinning
    /// is not configured yet and everything passes (CN policy still applies); a
    /// configured pin requires an exact (case/space/colon-insensitive) match.
    /// </summary>
    internal static bool PublisherThumbprintMatches(string? actualThumbprint, string? pinnedThumbprint)
    {
        string pinned = NormalizeThumbprint(pinnedThumbprint);
        if (pinned.Length == 0)
        {
            return true;
        }

        string actual = NormalizeThumbprint(actualThumbprint);
        return actual.Length > 0 &&
            string.Equals(actual, pinned, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeThumbprint(string? thumbprint) =>
        string.IsNullOrWhiteSpace(thumbprint)
            ? string.Empty
            : thumbprint.Replace(" ", string.Empty).Replace(":", string.Empty).Trim();

    /// <summary>
    /// Publisher trust policy. Only Deltempo's known signer CN values are trusted,
    /// compared as the exact CN component of the subject DN — never as a substring,
    /// so an unrelated subject that merely mentions a trusted name cannot pass.
    /// Checked after Authenticode verification has bound the signature to the file bytes.
    /// </summary>
    private static bool IsTrustedPublisher(string publisherSubject)
    {
        if (string.IsNullOrWhiteSpace(publisherSubject))
            return false;

        string[] trustedCommonNames = ["Deltempo", "Beso1227", "Deltempo Project"];

        foreach (string component in publisherSubject.Split(','))
        {
            string trimmed = component.Trim();
            if (trimmed.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
            {
                string cn = trimmed[3..].Trim();
                return trustedCommonNames.Any(t => string.Equals(cn, t, StringComparison.OrdinalIgnoreCase));
            }
        }

        return false;
    }

    private static bool TreeContainsReparsePoint(string root)
    {
        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = 0
            };
            foreach (FileSystemInfo entry in new DirectoryInfo(root).EnumerateFileSystemInfos("*", options))
            {
                if (PathSecurity.IsReparsePointOrLink(entry)) return true;
            }
            return false;
        }
        catch
        {
            // Cannot prove the tree is link-free: refuse the recursive delete.
            return true;
        }
    }

    public static void CleanupPendingUpdateArtifacts()
    {
        Task.Run(() =>
        {
            try
            {
                // 1. Startup Recovery: If primary executable is missing or truncated and .old exists, restore it!
                string currentExePath = Environment.ProcessPath ?? "";
                if (string.IsNullOrEmpty(currentExePath) || !File.Exists(currentExePath))
                {
                    currentExePath = Path.Combine(AppContext.BaseDirectory, "Deltempo.exe");
                }

                string backupPath = $"{currentExePath}.old";
                if (File.Exists(backupPath))
                {
                    if (!File.Exists(currentExePath) || new FileInfo(currentExePath).Length == 0)
                    {
                        try
                        {
                            // The .old file sits beside the exe, outside the restricted
                            // staging store. Never install it unverified: it must be a
                            // structurally valid PE (sibling rollback paths check MZ),
                            // and neither path may traverse a planted reparse point.
                            if (!PathSecurity.HasReparsePointComponent(backupPath) &&
                                !PathSecurity.HasReparsePointComponent(currentExePath) &&
                                PatchIntegrityVerifier.VerifyPeHeader(backupPath, out _))
                            {
                                File.Move(backupPath, currentExePath, overwrite: true);
                                System.Diagnostics.Trace.WriteLine("[Deltempo] Recovered main binary from .old backup on startup.");
                            }
                            else
                            {
                                System.Diagnostics.Trace.WriteLine("[Deltempo] Refused unverified or reparse-point .old backup restore on startup.");
                            }
                        }
                        catch { }
                    }
                    else
                    {
                        // Current binary is healthy; delete the superseded .old backup
                        try { File.Delete(backupPath); } catch { }
                    }
                }

                // 2. Clean up update transactions in CommonApplicationData
                string baseUpdatesDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    "Deltempo", "Updates");
                if (Directory.Exists(baseUpdatesDir))
                {
                    var threshold = DateTime.UtcNow.AddMinutes(-30);
                    foreach (var d in Directory.GetDirectories(baseUpdatesDir))
                    {
                        try
                        {
                            // Purge completed transactions immediately
                            string journalPath = Path.Combine(d, "transaction.json");
                            if (File.Exists(journalPath))
                            {
                                var journal = TransactionJournal.Load(Path.GetFileName(d));
                                if (journal != null && journal.State is TransactionState.Committed or TransactionState.RolledBack or TransactionState.Failed)
                                {
                                    if (TreeContainsReparsePoint(d)) continue;

                                    for (int retry = 0; retry < 3; retry++)
                                    {
                                        try
                                        {
                                            Directory.Delete(d, true);
                                            break;
                                        }
                                        catch (IOException)
                                        {
                                            Thread.Sleep(200);
                                        }
                                        catch (UnauthorizedAccessException)
                                        {
                                            Thread.Sleep(200);
                                        }
                                    }
                                    continue;
                                }
                            }

                            var di = new DirectoryInfo(d);
                            if (di.LastWriteTimeUtc < threshold && !TreeContainsReparsePoint(d))
                            {
                                Directory.Delete(d, true);
                            }
                        }
                        catch { }
                    }
                }

                // 3. Clean up old updater scripts and downloads in %TEMP% older than 15 minutes
                string tempDir = Path.GetTempPath();
                var dirInfo = new DirectoryInfo(tempDir);
                var tempThreshold = DateTime.UtcNow.AddMinutes(-15);

                foreach (var file in dirInfo.EnumerateFiles("deltempo_swap_*.cmd"))
                {
                    try
                    {
                        if (file.CreationTimeUtc < tempThreshold)
                            file.Delete();
                    }
                    catch { }
                }

                foreach (var file in dirInfo.EnumerateFiles("Deltempo_Update_*.exe"))
                {
                    try
                    {
                        if (file.CreationTimeUtc < tempThreshold)
                            file.Delete();
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[Deltempo] CleanupPendingUpdateArtifacts suppressed: {ex.Message}");
            }
        });
    }
}
