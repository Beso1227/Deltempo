using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

public enum OnlineSafetyVerdict
{
    SafeToDelete,       // Safe to delete, disposable cache or old installer
    SafeIfUnused,       // Safe if user no longer uses or wants the parent app/game, can be re-downloaded
    ReviewRequired,     // User data, config, portable app, or uncertain impact
    CriticalDoNotDelete // Windows OS system file, hypervisor disk, critical project
}

public class OnlineSafetyReport
{
    public string FilePath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public OnlineSafetyVerdict Verdict { get; set; } = OnlineSafetyVerdict.ReviewRequired;
    public string VerdictDisplay { get; set; } = "REVIEW REQUIRED";
    public int SafetyScore { get; set; } = 50;
    public string Origin { get; set; } = string.Empty;
    public string WhatIsIt { get; set; } = string.Empty;

    /// <summary>What the file does at runtime: the role it plays and what reads it.</summary>
    public string WhatItDoes { get; set; } = string.Empty;

    /// <summary>
    /// The file's current state, in plain English: signed or unsigned, how old it is,
    /// still referenced or stale, regenerable or irreplaceable.
    /// </summary>
    public string Condition { get; set; } = string.Empty;

    /// <summary>Short factual findings that support the verdict.</summary>
    public List<string> Evidence { get; set; } = new();

    /// <summary>How certain the analysis is about this verdict, 0-100.</summary>
    public int Confidence { get; set; } = 50;

    public string ImpactIfDeleted { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
    public string BadgeColor { get; set; } = "#F59E0B";
    public string BadgeBackground { get; set; } = "#2A1E0D";
    public string BadgeBorder { get; set; } = "#F59E0B";
    public string ProviderUsed { get; set; } = "Web Knowledge";
    /// <summary>
    /// True when the provider refused the request for an ACCOUNT-level reason - rate
    /// limit, no credit, unreachable provider, bad key, retired model - rather than
    /// for a reason specific to this file.
    /// </summary>
    /// <remarks>
    /// This flag is what stops a batch from hammering a provider that has already said
    /// no. Every further file would fail the same way, and each attempt costs the
    /// provider's own timeout (measured at 11-19s per file against a rate-limited
    /// endpoint), so a 500-file batch spent minutes failing instead of one fast stop.
    /// </remarks>
    public bool ProviderRefused { get; set; }
    /// <summary>Which refusal it was, so the UI can tell the user what to change.</summary>
    public AiFailureKind ProviderFailureKind { get; set; } = AiFailureKind.Unknown;
    public DateTime AnalyzedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// True only when the answer came from the source it claims: a successful provider
    /// reply, or the deliberate offline/built-in engine the user selected. A heuristic
    /// fallback after a provider error is NOT verified - it must stay retryable and
    /// must never be cached as if the provider had answered. This flag attests
    /// PROVENANCE only: an AI SafeToDelete verdict is never cached or served as
    /// verified (see the cache gates in OnlineFileIntelligenceService).
    /// </summary>
    public bool IsVerified { get; set; }

    public void ApplyBadgeColors()
    {
        switch (Verdict)
        {
            case OnlineSafetyVerdict.SafeToDelete:
                BadgeColor = "#10B981";      // Emerald Green
                BadgeBackground = "#0D2818";
                BadgeBorder = "#10B981";
                VerdictDisplay = "SAFE TO CLEAN";
                break;
            case OnlineSafetyVerdict.SafeIfUnused:
                BadgeColor = "#06B6D4";      // Electric Cyan
                BadgeBackground = "#0C2329";
                BadgeBorder = "#06B6D4";
                VerdictDisplay = "SAFE IF UNUSED";
                break;
            case OnlineSafetyVerdict.CriticalDoNotDelete:
                BadgeColor = "#EF4444";      // Destructive Red
                BadgeBackground = "#2A0E0E";
                BadgeBorder = "#EF4444";
                VerdictDisplay = "DO NOT DELETE";
                break;
            case OnlineSafetyVerdict.ReviewRequired:
            default:
                BadgeColor = "#F59E0B";      // Warning Amber
                BadgeBackground = "#2A1E0D";
                BadgeBorder = "#F59E0B";
                VerdictDisplay = "REVIEW REQUIRED";
                break;
        }
    }
}
