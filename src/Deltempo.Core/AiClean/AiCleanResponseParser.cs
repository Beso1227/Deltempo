using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace WinTempCleaner.Core.AiClean;

public sealed record AiCleanParsedNarration(
    string Headline,
    string Narration,
    IReadOnlyList<AiCleanPlanPriority> Priorities);

/// <summary>
/// Strict fail-closed parser for AI Clean's two response shapes. Anything outside the
/// allowlisted JSON keys, unknown/ungrounded scope ids, numeric claims, paths, or
/// overlong text is rejected so the caller falls back to deterministic local prose.
/// </summary>
public static class AiCleanResponseParser
{
    public const int MaxResponseCharacters = 12000;
    private const int MaxHeadlineLength = 160;
    private const int MaxNarrationLength = 320;
    private const int MaxReasonLength = 160;
    private const int MaxGreetingLength = 160;
    private const int MaxPriorities = 8;
    private const int MaxJsonDepth = 8;

    public static bool TryParseNarration(
        string? rawText,
        IEnumerable<string>? allowedScopeIds,
        out AiCleanParsedNarration? result,
        out string error)
    {
        result = null;
        error = string.Empty;

        var allowed = new HashSet<string>(
            allowedScopeIds?.Where(id => !string.IsNullOrWhiteSpace(id)) ?? Array.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);
        if (allowed.Count == 0)
        {
            error = "The scan digest has no scopes to ground a narration.";
            return false;
        }

        if (!TryExtractObject(rawText, out JsonDocument? document, out error))
        {
            return false;
        }

        using (document)
        {
            if (document is null)
            {
                error = "The AI response was empty.";
                return false;
            }

            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "The AI response was not a JSON object.";
                return false;
            }

            // Strict allowlist: an unexpected top-level property fails closed.
            foreach (JsonProperty property in root.EnumerateObject())
            {
                if (property.Name is not ("headline" or "narration" or "priorities"))
                {
                    error = $"Unexpected property '{property.Name}'.";
                    return false;
                }
            }

            if (!TryReadTextField(root, "headline", MaxHeadlineLength, out string headline, out error))
            {
                return false;
            }

            if (!TryReadTextField(root, "narration", MaxNarrationLength, out string narration, out error))
            {
                return false;
            }

            var priorities = new List<AiCleanPlanPriority>();
            if (root.TryGetProperty("priorities", out JsonElement prioritiesElement))
            {
                if (prioritiesElement.ValueKind != JsonValueKind.Array)
                {
                    error = "priorities must be an array.";
                    return false;
                }

                var seenScopes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var seenRanks = new HashSet<int>();
                int count = 0;
                foreach (JsonElement item in prioritiesElement.EnumerateArray())
                {
                    count++;
                    if (count > MaxPriorities)
                    {
                        error = "Too many priorities were returned.";
                        return false;
                    }

                    if (item.ValueKind != JsonValueKind.Object)
                    {
                        error = "Each priority must be a JSON object.";
                        return false;
                    }

                    foreach (JsonProperty property in item.EnumerateObject())
                    {
                        if (property.Name is not ("scopeId" or "rank" or "reason"))
                        {
                            error = $"Unexpected priority property '{property.Name}'.";
                            return false;
                        }
                    }

                    if (!TryReadIdentifierField(item, "scopeId", 96, out string scopeId, out error))
                    {
                        return false;
                    }

                    if (!allowed.Contains(scopeId))
                    {
                        error = $"Priority scope '{scopeId}' was not present in the scan digest.";
                        return false;
                    }

                    if (!seenScopes.Add(scopeId))
                    {
                        error = "A priority scope was returned more than once.";
                        return false;
                    }

                    if (!item.TryGetProperty("rank", out JsonElement rankElement) ||
                        rankElement.ValueKind != JsonValueKind.Number ||
                        !rankElement.TryGetInt32(out int rank) ||
                        rank < 1 ||
                        rank > MaxPriorities)
                    {
                        error = "Priority rank must be a small positive integer.";
                        return false;
                    }

                    if (!seenRanks.Add(rank))
                    {
                        error = "Priority ranks must be unique.";
                        return false;
                    }

                    if (!TryReadTextField(item, "reason", MaxReasonLength, out string reason, out error))
                    {
                        return false;
                    }

                    priorities.Add(new AiCleanPlanPriority(scopeId, rank, reason));
                }
            }

            result = new AiCleanParsedNarration(
                headline,
                narration,
                priorities.OrderBy(p => p.Rank).ToArray());
            return true;
        }
    }

    public static bool TryParseGreeting(string? rawText, out string greeting, out string error)
    {
        greeting = string.Empty;
        error = string.Empty;

        if (!TryExtractObject(rawText, out JsonDocument? document, out error))
        {
            return false;
        }

        using (document)
        {
            if (document is null)
            {
                error = "The AI greeting was empty.";
                return false;
            }

            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "The AI greeting was not a JSON object.";
                return false;
            }

            foreach (JsonProperty property in root.EnumerateObject())
            {
                if (!string.Equals(property.Name, "greeting", StringComparison.Ordinal))
                {
                    error = $"Unexpected greeting property '{property.Name}'.";
                    return false;
                }
            }

            if (!TryReadTextField(root, "greeting", MaxGreetingLength, out greeting, out error))
            {
                return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Rejects control characters, digits, percentages, and path separators. This keeps
    /// arbitrary model prose from smuggling invented measurements or paths into the UI.
    /// </summary>
    public static bool IsDisplaySafeText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
        {
            return false;
        }

        string trimmed = value.Trim();
        if (trimmed.Length == 0 || trimmed.Length > maxLength)
        {
            return false;
        }

        foreach (char c in trimmed)
        {
            if (char.IsControl(c) || char.IsDigit(c) || c == '%' || c == '/' || c == '\\')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Accepts a grounded scope identifier: letters, digits, dot, underscore and hyphen
    /// up to <paramref name="maxLength"/> characters. Scope ids such as <c>rule-123</c> are
    /// identifiers, not display prose, so digits are allowed here while path separators,
    /// whitespace and control characters stay rejected. Callers still must ground the
    /// identifier against the scan allowlist.
    /// </summary>
    public static bool IsSafeIdentifier(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
        {
            return false;
        }

        string trimmed = value.Trim();
        if (trimmed.Length == 0 || trimmed.Length > maxLength)
        {
            return false;
        }

        foreach (char c in trimmed)
        {
            if (!(char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryReadTextField(
        JsonElement parent,
        string propertyName,
        int maxLength,
        out string value,
        out string error)
    {
        value = string.Empty;
        error = string.Empty;

        if (!parent.TryGetProperty(propertyName, out JsonElement element) ||
            element.ValueKind != JsonValueKind.String)
        {
            error = $"Missing or non-string property '{propertyName}'.";
            return false;
        }

        string? raw = element.GetString();
        if (!IsDisplaySafeText(raw, maxLength))
        {
            error = $"Property '{propertyName}' is empty, too long, or contains a number, path, or control character.";
            return false;
        }

        value = raw!.Trim();
        return true;
    }

    private static bool TryReadIdentifierField(
        JsonElement parent,
        string propertyName,
        int maxLength,
        out string value,
        out string error)
    {
        value = string.Empty;
        error = string.Empty;

        if (!parent.TryGetProperty(propertyName, out JsonElement element) ||
            element.ValueKind != JsonValueKind.String)
        {
            error = $"Missing or non-string property '{propertyName}'.";
            return false;
        }

        string? raw = element.GetString();
        if (!IsSafeIdentifier(raw, maxLength))
        {
            error = $"Property '{propertyName}' is empty, too long, or contains an invalid identifier character.";
            return false;
        }

        value = raw!.Trim();
        return true;
    }

    private static bool TryExtractObject(string? rawText, out JsonDocument? document, out string error)
    {
        document = null;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(rawText))
        {
            error = "The AI response was empty.";
            return false;
        }

        if (rawText.Length > MaxResponseCharacters)
        {
            error = "The AI response exceeded the allowed size.";
            return false;
        }

        // The whole response must be one JSON object: leading or trailing prose could carry
        // an ungrounded claim that a naive substring parser would silently drop.
        string json = rawText.Trim();
        if (json.StartsWith("```", StringComparison.Ordinal))
        {
            int firstLineEnd = json.IndexOf('\n');
            if (firstLineEnd < 0 ||
                !json.EndsWith("```", StringComparison.Ordinal) ||
                json.Length <= firstLineEnd + 4)
            {
                error = "The AI response was not a single fenced JSON object.";
                return false;
            }

            json = json[(firstLineEnd + 1)..^3].Trim();
        }

        if (!json.StartsWith('{') || !json.EndsWith('}'))
        {
            error = "The AI response was not a single JSON object.";
            return false;
        }

        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = MaxJsonDepth
            });
            return true;
        }
        catch (JsonException)
        {
            error = "The AI response was not valid JSON.";
            return false;
        }
    }
}
