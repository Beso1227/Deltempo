using System;
using WinTempCleaner.Models;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Regression tests for the run-1 audit findings on the app/startup AI parsers:
/// a provider reply with a missing, unknown, or malformed verdict must fail closed
/// (AiProviderException MalformedResponse, which the callers label as an uncached
/// local fallback) instead of defaulting to "Safe to Remove"/"SafeToDisable".
/// </summary>
public class AiVerdictFailClosedTests
{
    private static InstalledAppItem App() => new()
    {
        DisplayName = "Microsoft Visual C++ Redistributable",
        Publisher = "Microsoft Corporation",
        DisplayVersion = "14.0.0"
    };

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"whatIsIt\":\"A runtime.\",\"category\":\"Runtimes\"}")]
    [InlineData("{\"whatIsIt\":\"A runtime.\",\"safetyVerdict\":\"\"}")]
    [InlineData("{\"whatIsIt\":\"A runtime.\",\"safetyVerdict\":\"Totally Safe Bro\"}")]
    [InlineData("{\"whatIsIt\":\"\",\"safetyVerdict\":\"Safe to Remove\"}")]
    [InlineData("not json at all")]
    [InlineData("")]
    public void AppParser_MissingUnknownOrMalformedVerdict_ThrowsMalformedResponse(string raw)
    {
        var ex = Assert.Throws<AiProviderException>(() =>
            AppIntelligenceService.ParseAiStructuredJson(raw, App()));

        Assert.Equal(AiFailureKind.MalformedResponse, ex.Kind);
    }

    [Fact]
    public void AppParser_AllowlistedVerdict_IsAcceptedAndCanonicalized()
    {
        var report = AppIntelligenceService.ParseAiStructuredJson(
            "{\"whatIsIt\":\"A runtime library.\",\"category\":\"Runtimes\",\"safetyVerdict\":\"core runtime / driver - keep\",\"removalImpact\":\"Breaks dependent apps.\"}",
            App());

        Assert.Equal("Core Runtime / Driver - Keep", report.SafetyVerdict);
        Assert.True(report.IsCoreRuntime);
        Assert.Equal("A runtime library.", report.WhatIsIt);
    }

    [Fact]
    public void AppParser_SafeVerdict_DoesNotClaimCoreRuntime()
    {
        var report = AppIntelligenceService.ParseAiStructuredJson(
            "{\"whatIsIt\":\"A game.\",\"safetyVerdict\":\"Safe to Remove\"}",
            App());

        Assert.Equal("Safe to Remove", report.SafetyVerdict);
        Assert.False(report.IsCoreRuntime);
        Assert.Equal("General", report.Category);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"what_is_it\":\"A helper.\"}")]
    [InlineData("{\"what_is_it\":\"A helper.\",\"disable_verdict\":\"Bogus\"}")]
    [InlineData("{\"what_is_it\":\"\",\"disable_verdict\":\"SafeToDisable\"}")]
    [InlineData("not json at all")]
    [InlineData("")]
    public void StartupParser_MissingUnknownOrMalformedVerdict_ThrowsMalformedResponse(string raw)
    {
        var ex = Assert.Throws<AiProviderException>(() =>
            StartupIntelligenceService.ParseStructuredAiResponse(raw, "TestProvider (model)"));

        Assert.Equal(AiFailureKind.MalformedResponse, ex.Kind);
    }

    [Theory]
    [InlineData("SafeToDisable", StartupDisableVerdict.SafeToDisable)]
    [InlineData("Caution", StartupDisableVerdict.Caution)]
    [InlineData("DoNotDisable", StartupDisableVerdict.DoNotDisable)]
    public void StartupParser_AllowlistedVerdict_IsAccepted(string verdict, StartupDisableVerdict expected)
    {
        var report = StartupIntelligenceService.ParseStructuredAiResponse(
            $"{{\"what_is_it\":\"A helper.\",\"disable_verdict\":\"{verdict}\",\"impact_if_disabled\":\"Some impact.\",\"recommendation\":\"Advice.\"}}",
            "TestProvider (model)");

        Assert.Equal(expected, report.Verdict);
        Assert.Equal("TestProvider (model)", report.ProviderUsed);
    }

    [Fact]
    public void AppBadge_UnknownVerdict_IsNotGreen()
    {
        var report = new AppAiReport { SafetyVerdict = "SomethingElse" };
        report.ApplyBadgeColors();

        // Green (#10B981) is reserved for an explicit allowlisted Safe verdict;
        // anything unrecognised must not render as safe.
        Assert.NotEqual("#10B981", report.BadgeColor);
    }

    [Fact]
    public void AppCacheKey_DifferentVersionOrInstallLocation_Differs()
    {
        var settings = new AppSettings();
        var v1 = new WinTempCleaner.Models.InstalledAppItem
        {
            Publisher = "Microsoft Corporation",
            DisplayName = "Microsoft Visual C++ Redistributable",
            DisplayVersion = "14.0.1",
            InstallLocation = @"C:\Program Files\VC"
        };
        var upgraded = new WinTempCleaner.Models.InstalledAppItem
        {
            Publisher = "Microsoft Corporation",
            DisplayName = "Microsoft Visual C++ Redistributable",
            DisplayVersion = "14.0.2",
            InstallLocation = @"C:\Program Files\VC"
        };
        var relocated = new WinTempCleaner.Models.InstalledAppItem
        {
            Publisher = "Microsoft Corporation",
            DisplayName = "Microsoft Visual C++ Redistributable",
            DisplayVersion = "14.0.1",
            InstallLocation = @"D:\Apps\VC"
        };

        string key = AppIntelligenceService.GetCacheKey(v1, settings);
        Assert.Equal(key, AppIntelligenceService.GetCacheKey(v1, settings));
        Assert.NotEqual(key, AppIntelligenceService.GetCacheKey(upgraded, settings));
        Assert.NotEqual(key, AppIntelligenceService.GetCacheKey(relocated, settings));
    }

    [Fact]
    public void StartupCacheKey_DifferentDirectory_Differs()
    {
        string a = StartupIntelligenceService.GetCacheKey("Helper", @"C:\a\helper.exe");
        string b = StartupIntelligenceService.GetCacheKey("Helper", @"C:\b\helper.exe");

        Assert.Equal(a, StartupIntelligenceService.GetCacheKey("Helper", @"C:\a\helper.exe"));
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Redact_MasksQueryKeyGoogleKeyAndOtherUserProfile()
    {
        string query = WinTempCleaner.Core.Diagnostics.LiveDiagnostics.Redact(
            "https://generativelanguage.googleapis.com/v1beta/models?key=AIzaSyDummyKey0123456789&x=1");
        Assert.DoesNotContain("AIzaSyDummyKey0123456789", query);
        Assert.Contains("key=<REDACTED>", query);

        string otherUser = WinTempCleaner.Core.Diagnostics.LiveDiagnostics.Redact(
            @"C:\Users\SomeoneElse\Documents\notes.txt");
        Assert.DoesNotContain("SomeoneElse", otherUser);
        Assert.Contains("[USER]", otherUser);
    }

    [Fact]
    public void OptimizeBoot_SkipsItemsWhoseVerdictIsNotSafeToDisable()
    {
        var essential = new StartupItem
        {
            Name = "WavesMaxxAudio",
            Impact = BootImpact.High,
            DisableVerdict = StartupDisableVerdict.DoNotDisable,
            IsEnabled = true,
            IsFileMissing = false
        };
        var caution = new StartupItem
        {
            Name = "SyncHelperUpdate",
            Command = "sync update helper",
            Impact = BootImpact.High,
            DisableVerdict = StartupDisableVerdict.Caution,
            IsEnabled = true,
            IsFileMissing = false
        };

        var disabled = StartupManagerService.OptimizeBoot(new[] { essential, caution });

        Assert.Empty(disabled);
        Assert.True(essential.IsEnabled);
        Assert.True(caution.IsEnabled);
    }
}
