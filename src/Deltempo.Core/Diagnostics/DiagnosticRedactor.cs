using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using WinTempCleaner.Core.Safety;

namespace WinTempCleaner.Core.Diagnostics;

/// <summary>
/// Central redaction for everything that leaves the machine in a
/// diagnostic bundle or a GitHub issue body. Built ON TOP of
/// <see cref="LiveDiagnostics.Redact"/> (secret assignments, bearer/
/// API tokens, home-profile masking) and adds the incident-specific
/// rules: email addresses, password-like assignments in free text,
/// and personal names after a masked profile prefix. Operational
/// evidence — exception types, error codes, relative/system paths,
/// sizes, timestamps, operation IDs — is preserved deliberately:
/// it is what lets a maintainer (or an agent) reproduce the fault.
/// </summary>
public static class DiagnosticRedactor
{
    private static readonly Regex EmailPattern = new(
        @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}",
        RegexOptions.Compiled);

    // Optional quote after the label: JSON shapes (`"password":"…"`) otherwise never match.
    private static readonly Regex PasswordAssignment = new(
        @"(?i)(password|passwd|pwd|passphrase)""?\s*[:=]\s*(""[^""]*""|[^,\s}]+)",
        RegexOptions.Compiled);

    /// <summary>Redacts one free-text value. Null/empty pass through as empty.</summary>
    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        string result = LiveDiagnostics.Redact(text);
        result = EmailPattern.Replace(result, "<EMAIL>");
        result = PasswordAssignment.Replace(result, "$1=<REDACTED>");
        return result;
    }

    /// <summary>
    /// Redacts a token that might be a copied credential. Values that
    /// look like our own incident/operation identifiers (INC-…,
    /// GUIDs, short hex session ids) are correlation evidence, not
    /// secrets, and survive untouched.
    /// </summary>
    public static string RedactToken(string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return string.Empty;
        }

        if (IsIdentifierShaped(token))
        {
            return token;
        }

        return token.Length >= 40 ? "<REDACTED>" : token;
    }

    private static bool IsIdentifierShaped(string token)
    {
        if (token.StartsWith("INC-", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // GUIDs and short hex session ids are identifiers; a long
        // (>=40 chars) unbroken alphanumeric run is treated as a
        // credential even if it happens to be identifier-shaped.
        if (token.Length >= 40)
        {
            return Guid.TryParse(token, out _);
        }

        return token.All(c => char.IsLetterOrDigit(c) || c == '-');
    }

    /// <summary>
    /// Masks a filesystem path for reporting: keeps the structure an
    /// agent needs (relative remainder, extension) while replacing
    /// the profile prefix with %USERPROFILE% and any other user's
    /// segment with [USER].
    /// </summary>
    public static string RedactPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return string.Empty;
        }

        string result = path;

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
        {
            result = result.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }

        result = Regex.Replace(
            result,
            @"(?i)([A-Z]:\\Users\\)[^\\/\s""]+",
            "${1}[USER]");

        // UNC profiles (`\\server\share\Users\<name>`) carry a username too.
        result = Regex.Replace(
            result,
            @"(?i)(\\\\[^""\s]+?\\Users\\)[^\\/\s""]+",
            "${1}[USER]");

        return result;
    }

    /// <summary>Redacts every string in a block of log lines, line by line.</summary>
    public static List<string> RedactLines(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines.Select(l => Redact(l)).ToList();
    }

    /// <summary>
    /// True when the text still contains anything the redactor would
    /// have removed (a known secret shape, an email, or a raw home
    /// path). Used by tests and as a bundle-writer self-check.
    /// </summary>
    public static bool ContainsUnredactedSecret(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        if (EmailPattern.IsMatch(text) || PasswordAssignment.IsMatch(text))
        {
            return true;
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home) &&
            text.Contains(home, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !string.Equals(text, LiveDiagnostics.Redact(text), StringComparison.Ordinal);
    }

    internal static bool HasReparseComponent(string path) =>
        PathSecurity.HasReparsePointComponent(path);
}
