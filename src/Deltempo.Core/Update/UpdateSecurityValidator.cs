using System.IO;
using System.Net;
using System.Text.RegularExpressions;

namespace WinTempCleaner.Core.Update;

/// <summary>
/// Validates update download URLs to prevent SSRF, MITM, or untrusted payload staging.
/// Enforces HTTPS and origin from official GitHub release distribution hosts and repository paths.
/// Also validates the final URI after HTTP redirects to prevent redirect bypass.
/// </summary>
public static class UpdateSecurityValidator
{
    /// <summary>
    /// Only the standard HTTPS port is allowed; non-standard ports are a common bypass trick.
    /// </summary>
    private const int AllowedHttpsPort = 443;

    /// <summary>
    /// Percent-encoded path traversal sequences that must be rejected even after decoding.
    ///
    /// <para>
    /// <see cref="RegexOptions.NonBacktracking"/> makes the match linear in the length of the
    /// path, so a hostile URL can never burn wall-clock time however the path is crafted. The
    /// timeout is a defence-in-depth backstop only; it used to be the primary limit, and a
    /// loaded CI agent could miss the 100 ms budget on a perfectly ordinary release URL,
    /// which surfaced as a <see cref="RegexMatchTimeoutException"/> escaping the validator.
    /// </para>
    /// </summary>
    private static readonly Regex TraversalPattern = new(
        @"(%2e%2e|%2e%2e%2f|%2e%2e%5c|\.\.|/\\\.\\\.|\\\.\.)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromMilliseconds(100));

    private static readonly string[] ArtifactFileNames = ["Deltempo.exe", "Deltempo-arm64.exe", "WinTempCleaner.exe", "deltempo_cli.exe", "deltempo_cli-arm64.exe", "checksums.sha256"];

    private static readonly string[] ManifestFileNames = ["update-manifest.json", "Deltempo.exe", "WinTempCleaner.exe", "deltempo_cli.exe", "checksums.sha256"];

    public static bool IsValidDownloadUrl(string url, out string reason)
    {
        reason = string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            reason = "URL is empty.";
            return false;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            reason = "Malformed URI.";
            return false;
        }

        return ValidateUri(uri, ArtifactFileNames, out reason);
    }

    /// <summary>
    /// Validates a signed-manifest URL. Same origin rules as artifact downloads, but the
    /// filename allowlist includes <c>update-manifest.json</c> — validating the manifest
    /// with <see cref="IsValidDownloadUrl"/> rejected every real manifest before signature
    /// verification could run.
    /// </summary>
    public static bool IsValidManifestUrl(string url, out string reason)
    {
        reason = string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            reason = "URL is empty.";
            return false;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            reason = "Malformed URI.";
            return false;
        }

        return ValidateUri(uri, ManifestFileNames, out reason);
    }

    /// <summary>
    /// Validates the target of an HTTP redirect hop. GitHub release downloads redirect
    /// from <c>github.com</c> to signed CDN URLs on <c>*.githubusercontent.com</c> whose
    /// paths are opaque tokens — the strict release-path/filename rules that apply to the
    /// initial URL would reject every real redirect. Redirect targets therefore get the
    /// origin rules only (HTTPS, default port, no user-info, allowlisted GitHub hosts,
    /// no traversal); body integrity is enforced by the manifest signature / expected
    /// SHA-256 checked after download, not by the redirect path shape.
    /// </summary>
    public static bool IsValidRedirectTarget(Uri finalUri, out string reason)
    {
        reason = string.Empty;
        if (finalUri == null)
        {
            reason = "Final URI is null.";
            return false;
        }

        if (finalUri.Scheme != Uri.UriSchemeHttps)
        {
            reason = "Protocol must strictly be HTTPS.";
            return false;
        }

        if (finalUri.Port != 0 && finalUri.Port != AllowedHttpsPort)
        {
            reason = $"Non-standard HTTPS port '{finalUri.Port}'. Only port {AllowedHttpsPort} is allowed.";
            return false;
        }

        if (!string.IsNullOrEmpty(finalUri.UserInfo))
        {
            reason = "URL contains user-info credentials.";
            return false;
        }

        if (!IsAllowedHost(finalUri.Host))
        {
            reason = $"Untrusted redirect host '{finalUri.Host}'. Must strictly originate from verified GitHub domains.";
            return false;
        }

        string path = finalUri.AbsolutePath;
        string decodedPath;
        try
        {
            decodedPath = WebUtility.UrlDecode(path);
        }
        catch
        {
            decodedPath = path;
        }

        if (ContainsTraversal(path) || ContainsTraversal(decodedPath))
        {
            reason = "URL path contains traversal sequences.";
            return false;
        }

        return true;
    }

    private static bool IsAllowedHost(string host)
    {
        string lowered = host.ToLowerInvariant();
        return lowered.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
               lowered.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase) ||
               lowered.Equals("githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
               lowered.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ValidateUri(Uri uri, string[] allowedFileNames, out string reason)
    {
        reason = string.Empty;

        // Protocol must strictly be HTTPS.
        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            reason = "Protocol must strictly be HTTPS.";
            return false;
        }

        // Port must be the default HTTPS port (443) or explicitly omitted.
        if (uri.Port != 0 && uri.Port != AllowedHttpsPort)
        {
            reason = $"Non-standard HTTPS port '{uri.Port}'. Only port {AllowedHttpsPort} is allowed.";
            return false;
        }

        // Reject user-info (e.g. https://user:pass@host/) — a common URL-tricking technique.
        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            reason = "URL contains user-info credentials.";
            return false;
        }

        string host = uri.Host.ToLowerInvariant();
        bool isAllowedHost = host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                             host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase) ||
                             host.Equals("githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
                             host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);

        if (!isAllowedHost)
        {
            reason = $"Untrusted download host '{host}'. Must strictly originate from verified GitHub domains.";
            return false;
        }

        // Reject encoded or literal path traversal in the path.
        string path = uri.AbsolutePath;
        string decodedPath;
        try
        {
            decodedPath = WebUtility.UrlDecode(path);
        }
        catch
        {
            decodedPath = path;
        }

        if (ContainsTraversal(path) || ContainsTraversal(decodedPath))
        {
            reason = "URL path contains traversal sequences.";
            return false;
        }

        // Strict path validation: must be under Beso1227/Deltempo/releases/download/
        if (!path.StartsWith("/Beso1227/Deltempo/releases/download/", StringComparison.OrdinalIgnoreCase))
        {
            reason = $"Untrusted download path '{path}'. Must originate from Beso1227/Deltempo releases.";
            return false;
        }

        // Validate artifact filename.
        string fileName = Path.GetFileName(path);
        if (!allowedFileNames.Any(f => f.Equals(fileName, StringComparison.OrdinalIgnoreCase)))
        {
            reason = $"Unexpected artifact filename '{fileName}'. Expected one of: {string.Join(", ", allowedFileNames)}.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// True when the path contains a traversal sequence. A match that cannot be evaluated
    /// within the backstop timeout is treated as a match: a path the validator cannot read
    /// is a path it must not trust.
    /// </summary>
    private static bool ContainsTraversal(string path)
    {
        try
        {
            return TraversalPattern.IsMatch(path);
        }
        catch (RegexMatchTimeoutException)
        {
            return true;
        }
    }
}
