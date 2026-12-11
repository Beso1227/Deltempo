using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

/// <summary>
/// A parsed disk query: every condition must match (AND). Tokens that
/// cannot be understood are collected in <see cref="IgnoredTokens"/>
/// and named to the user — never silently dropped.
/// </summary>
public sealed class ParsedDiskQuery
{
    private readonly List<Func<FolderScanEntry, bool>> _conditions = new();

    public List<string> Descriptions { get; } = new();
    public List<string> IgnoredTokens { get; } = new();
    public bool IsEmpty => _conditions.Count == 0;

    internal void AddCondition(string description, Func<FolderScanEntry, bool> predicate)
    {
        Descriptions.Add(description);
        _conditions.Add(predicate);
    }

    public bool Matches(FolderScanEntry entry)
    {
        return _conditions.All(c => c(entry));
    }

    public List<FolderScanEntry> Apply(IEnumerable<FolderScanEntry> entries)
    {
        return entries.Where(Matches).ToList();
    }
}

/// <summary>Outcome of the plain-words translator: a query plus the words it could not use.</summary>
public sealed class DiskQueryTranslation
{
    public string Query { get; set; } = string.Empty;
    public List<string> IgnoredWords { get; set; } = new();
}

/// <summary>
/// The disk query grammar (`size>500mb ext:mp4 used>1y`, `*.zip`,
/// `name:invoice`, `modified>2026-01-01`) plus an offline
/// plain-words translator. The translator's output is a normal
/// query string meant to be shown editable before it runs — a
/// natural-language box that hides what it searched is a black box.
/// </summary>
public static class DiskQueryService
{
    private static readonly Regex SizePattern = new(
        @"^(\d+(?:[.,]\d+)?)\s*(tib|gib|mib|kib|tb|gb|mb|kb|b)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static ParsedDiskQuery Parse(string query, DateTime? nowUtc = null)
    {
        var parsed = new ParsedDiskQuery();
        DateTime now = nowUtc ?? DateTime.UtcNow;
        if (string.IsNullOrWhiteSpace(query))
        {
            return parsed;
        }

        foreach (string token in Tokenize(query))
        {
            if (!TryParseToken(token, parsed, now))
            {
                parsed.IgnoredTokens.Add(token);
            }
        }

        return parsed;
    }

    public static DiskQueryTranslation TranslatePlainWords(string text, DateTime? nowUtc = null)
    {
        var translation = new DiskQueryTranslation();
        if (string.IsNullOrWhiteSpace(text))
        {
            return translation;
        }

        string remaining = text.ToLowerInvariant();
        var conditions = new List<string>();

        void Consume(string phrase, string condition)
        {
            if (remaining.Contains(phrase, StringComparison.Ordinal))
            {
                remaining = remaining.Replace(phrase, " ", StringComparison.Ordinal);
                if (!conditions.Contains(condition))
                {
                    conditions.Add(condition);
                }
            }
        }

        // "not opened in a year" / "haven't opened for 2 years" -> used>Ny
        var unusedMatch = Regex.Match(
            remaining,
            @"(not|never|haven'?t|hasn'?t|unused)\s+(opened|used|touched|accessed)(\s+(in|for))?\s+(a\s+year|an\s+year|(\d+)\s+years?)");
        if (unusedMatch.Success)
        {
            int years = 1;
            if (unusedMatch.Groups[6].Success)
            {
                years = int.Parse(unusedMatch.Groups[6].Value, CultureInfo.InvariantCulture);
            }

            conditions.Add($"used>{years}y");
            remaining = remaining.Remove(unusedMatch.Index, unusedMatch.Length).Insert(unusedMatch.Index, " ");
        }

        // "not touched for 6 months" / "unused for 90 days" -> used>6mo / used>90d
        var unusedDuration = Regex.Match(
            remaining,
            @"(not|never|haven'?t|hasn'?t|unused)\s+(opened|used|touched|accessed)(\s+(in|for))?\s+(\d+)\s+(months?|weeks?|days?)");
        if (unusedDuration.Success)
        {
            string amount = unusedDuration.Groups[5].Value;
            string unitWord = unusedDuration.Groups[6].Value;
            string suffix = unitWord.StartsWith("month", StringComparison.Ordinal) ? "mo"
                : unitWord.StartsWith("week", StringComparison.Ordinal) ? "w"
                : "d";
            conditions.Add($"used>{amount}{suffix}");
            remaining = remaining.Remove(unusedDuration.Index, unusedDuration.Length).Insert(unusedDuration.Index, " ");
        }

        // Explicit sizes: "larger than 500 MB", "over 2 GB", "bigger than 100mb"
        var explicitSize = Regex.Match(
            remaining,
            @"(larger|bigger|greater|more)\s+than\s+(\d+(?:[.,]\d+)?)\s*(tb|gb|mb|kb|tib|gib|mib|kib)?\b" +
            @"|(over|above|at least)\s+(\d+(?:[.,]\d+)?)\s*(tb|gb|mb|kb|tib|gib|mib|kib)?\b");
        if (explicitSize.Success)
        {
            string amount = explicitSize.Groups[2].Success ? explicitSize.Groups[2].Value : explicitSize.Groups[5].Value;
            string? unit = explicitSize.Groups[3].Success && explicitSize.Groups[3].Value.Length > 0
                ? explicitSize.Groups[3].Value
                : explicitSize.Groups[6].Success ? explicitSize.Groups[6].Value : null;
            string condition = unit == null ? $"size>{amount}mb" : $"size>{amount}{unit.ToLowerInvariant()}";
            if (!conditions.Contains(condition))
            {
                conditions.Add(condition);
            }

            remaining = remaining.Remove(explicitSize.Index, explicitSize.Length).Insert(explicitSize.Index, " ");
        }

        Consume("videos", "ext:mp4,mkv,avi,mov,wmv,webm");
        Consume("movies", "ext:mp4,mkv,avi,mov,wmv,webm");
        Consume("photos", "ext:jpg,jpeg,png,heic,webp,gif,bmp");
        Consume("pictures", "ext:jpg,jpeg,png,heic,webp,gif,bmp");
        Consume("images", "ext:jpg,jpeg,png,heic,webp,gif,bmp");
        Consume("music", "ext:mp3,flac,wav,aac,ogg");
        Consume("audio", "ext:mp3,flac,wav,aac,ogg");
        Consume("documents", "ext:pdf,doc,docx,xls,xlsx,ppt,pptx,txt");
        Consume("archives", "ext:zip,rar,7z,tar,gz,iso");
        Consume("zip files", "ext:zip");

        // Size adjectives survive kind-word removal ("big videos" -> "big ");
        // the threshold follows the kind that was matched.
        var sizeWord = Regex.Match(remaining, @"\b(big|large|huge)\b");
        if (sizeWord.Success)
        {
            remaining = remaining.Remove(sizeWord.Index, sizeWord.Length).Insert(sizeWord.Index, " ");
            string sizeCondition = conditions.Any(c => c.Contains("ext:jpg", StringComparison.Ordinal))
                ? "size>10mb"
                : "size>1gb";
            if (!conditions.Contains(sizeCondition))
            {
                conditions.Add(sizeCondition);
            }
        }
        Consume("old files", "modified>1y");
        Consume("recent files", "modified<30d");
        Consume("recent", "modified<30d");

        var stopWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "i", "me", "my", "the", "a", "an", "in", "for", "of", "than", "over",
            "find", "show", "list", "get", "files", "file", "that", "those", "this",
            "and", "or", "on", "at", "to", "with", "please", "big", "large", "huge",
        };
        translation.IgnoredWords = Regex.Matches(remaining, @"[a-z][a-z'-]*")
            .Select(m => m.Value)
            .Where(w => !stopWords.Contains(w))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(w => w, StringComparer.Ordinal)
            .ToList();
        translation.Query = string.Join(" ", conditions);
        return translation;
    }

    private static IEnumerable<string> Tokenize(string query)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        char? quote = null;
        foreach (char c in query)
        {
            if (quote.HasValue)
            {
                if (c == quote.Value)
                {
                    quote = null;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c == '"' || c == '\'')
            {
                quote = c;
            }
            else if (char.IsWhiteSpace(c))
            {
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    private static bool TryParseToken(string token, ParsedDiskQuery parsed, DateTime now)
    {
        string lower = token.ToLowerInvariant();

        if (TryParseComparison(lower, "size", out string sizeOp, out string sizeRest))
        {
            if (!TryParseSizeBytes(sizeRest, out long bytes))
            {
                return false;
            }

            parsed.AddCondition(
                $"size {sizeOp} {TargetFolderInfo.FormatBytes(bytes)}",
                e => Compare(e.SizeBytes, sizeOp, bytes));
            return true;
        }

        foreach (string dateField in new[] { "modified", "changed", "used", "accessed", "age" })
        {
            if (TryParseComparison(lower, dateField, out string op, out string rest))
            {
                return TryAddDateCondition(parsed, dateField, op, rest, now);
            }
        }

        if (lower.StartsWith("ext:", StringComparison.Ordinal))
        {
            string[] exts = lower[4..]
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(e => e.StartsWith(".", StringComparison.Ordinal) ? e : "." + e)
                .ToArray();
            if (exts.Length == 0)
            {
                return false;
            }

            parsed.AddCondition(
                $"extension {string.Join(", ", exts)}",
                e => exts.Contains(Path.GetExtension(e.RelativePath).ToLowerInvariant()));
            return true;
        }

        if (lower.StartsWith("name:", StringComparison.Ordinal) && lower.Length > 5)
        {
            string needle = token[5..];
            parsed.AddCondition(
                $"name contains \"{needle}\"",
                e => Path.GetFileName(e.RelativePath).Contains(needle, StringComparison.OrdinalIgnoreCase));
            return true;
        }

        if (lower.StartsWith("path:", StringComparison.Ordinal) && lower.Length > 5)
        {
            string needle = token[5..];
            parsed.AddCondition(
                $"path contains \"{needle}\"",
                e => e.RelativePath.Contains(needle, StringComparison.OrdinalIgnoreCase));
            return true;
        }

        if (lower.Contains(':'))
        {
            return false;
        }

        if (lower.Contains('*') || lower.Contains('?'))
        {
            string pattern = lower;
            parsed.AddCondition(
                $"name matches \"{token}\"",
                e => WildcardMatch(Path.GetFileName(e.RelativePath).ToLowerInvariant(), pattern));
            return true;
        }

        string bare = token;
        parsed.AddCondition(
            $"name or path contains \"{bare}\"",
            e => e.RelativePath.Contains(bare, StringComparison.OrdinalIgnoreCase));
        return true;
    }

    private static bool TryAddDateCondition(
        ParsedDiskQuery parsed,
        string field,
        string op,
        string rest,
        DateTime now)
    {
        bool useAccess = field is "used" or "accessed" or "age";

        if (DateTime.TryParseExact(rest, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime date))
        {
            parsed.AddCondition(
                $"{field} {op} {rest}",
                e => Compare(useAccess ? e.LastAccessUtc : e.LastWriteUtc, op, date));
            return true;
        }

        if (!TryParseDuration(rest, out TimeSpan duration))
        {
            return false;
        }

        DateTime cutoff = now - duration;
        if (op is ">" or ">=")
        {
            // "used>1y" means untouched for over a year: older than the cutoff.
            parsed.AddCondition(
                $"{field} older than {rest}",
                e => Compare(useAccess ? e.LastAccessUtc : e.LastWriteUtc, op == ">" ? "<" : "<=", cutoff));
        }
        else
        {
            parsed.AddCondition(
                $"{field} newer than {rest}",
                e => Compare(useAccess ? e.LastAccessUtc : e.LastWriteUtc, op == "<" ? ">" : ">=", cutoff));
        }

        return true;
    }

    private static bool TryParseComparison(string token, string field, out string op, out string rest)
    {
        foreach (string candidate in new[] { field + ">=", field + "<=", field + ">", field + "<", field + "=" })
        {
            if (token.StartsWith(candidate, StringComparison.Ordinal))
            {
                op = candidate[field.Length..];
                rest = token[candidate.Length..];
                return rest.Length > 0;
            }
        }

        op = string.Empty;
        rest = string.Empty;
        return false;
    }

    private static bool TryParseSizeBytes(string text, out long bytes)
    {
        bytes = 0;
        var match = SizePattern.Match(text.Trim());
        if (!match.Success)
        {
            return false;
        }

        if (!double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Any,
                CultureInfo.InvariantCulture, out double value))
        {
            return false;
        }

        double multiplier = match.Groups[2].Value.ToLowerInvariant() switch
        {
            "kib" => 1024d,
            "mib" => 1024d * 1024,
            "gib" => 1024d * 1024 * 1024,
            "tib" => 1024d * 1024 * 1024 * 1024,
            "kb" => 1024d,
            "mb" => 1024d * 1024,
            "gb" => 1024d * 1024 * 1024,
            "tb" => 1024d * 1024 * 1024 * 1024,
            _ => 1024d * 1024, // Bare numbers are read as megabytes, matching common CLI habit.
        };

        bytes = (long)(value * multiplier);
        return true;
    }

    private static bool TryParseDuration(string text, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        var match = Regex.Match(text.Trim(), @"^(\d+(?:\.\d+)?)(d|w|mo|y)$", RegexOptions.CultureInvariant);
        if (!match.Success)
        {
            return false;
        }

        double amount = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        duration = match.Groups[2].Value switch
        {
            "d" => TimeSpan.FromDays(amount),
            "w" => TimeSpan.FromDays(amount * 7),
            "mo" => TimeSpan.FromDays(amount * 30),
            "y" => TimeSpan.FromDays(amount * 365),
            _ => TimeSpan.Zero,
        };
        return true;
    }

    private static bool Compare(long actual, string op, long expected)
    {
        return op switch
        {
            ">" => actual > expected,
            ">=" => actual >= expected,
            "<" => actual < expected,
            "<=" => actual <= expected,
            _ => actual == expected,
        };
    }

    private static bool Compare(DateTime actual, string op, DateTime expected)
    {
        int cmp = actual.CompareTo(expected);
        return op switch
        {
            ">" => cmp > 0,
            ">=" => cmp >= 0,
            "<" => cmp < 0,
            "<=" => cmp <= 0,
            _ => cmp == 0,
        };
    }

    private static bool WildcardMatch(string value, string pattern)
    {
        int v = 0, p = 0, star = -1, retry = 0;
        while (v < value.Length)
        {
            if (p < pattern.Length && (pattern[p] == '?' || pattern[p] == value[v]))
            {
                v++;
                p++;
            }
            else if (p < pattern.Length && pattern[p] == '*')
            {
                star = p++;
                retry = v;
            }
            else if (star != -1)
            {
                p = star + 1;
                v = ++retry;
            }
            else
            {
                return false;
            }
        }

        while (p < pattern.Length && pattern[p] == '*')
        {
            p++;
        }

        return p == pattern.Length;
    }
}
