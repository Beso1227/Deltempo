using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using WinTempCleaner.Core.Update;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins architecture-aware update asset selection: Arm64 machines get the native
/// Deltempo-arm64.exe (previously the updater only ever selected the x64 asset),
/// the signed manifest stays x64-only, and there is no cross-architecture fallback.
/// </summary>
public class Arm64AssetSelectionTests
{
    private static JsonElement Assets(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("assets").Clone();
    }

    private const string FullAssetList = """
        { "assets": [
            { "name": "Deltempo.exe", "browser_download_url": "https://github.com/Beso1227/Deltempo/releases/download/v9/Deltempo.exe", "size": 100 },
            { "name": "Deltempo-arm64.exe", "browser_download_url": "https://github.com/Beso1227/Deltempo/releases/download/v9/Deltempo-arm64.exe", "size": 90 },
            { "name": "deltempo_cli.exe", "browser_download_url": "https://github.com/Beso1227/Deltempo/releases/download/v9/deltempo_cli.exe", "size": 50 },
            { "name": "deltempo_cli-arm64.exe", "browser_download_url": "https://github.com/Beso1227/Deltempo/releases/download/v9/deltempo_cli-arm64.exe", "size": 45 },
            { "name": "checksums.sha256", "browser_download_url": "https://github.com/Beso1227/Deltempo/releases/download/v9/checksums.sha256", "size": 1 },
            { "name": "update-manifest.json", "browser_download_url": "https://github.com/Beso1227/Deltempo/releases/download/v9/update-manifest.json", "size": 2 }
        ] }
        """;

    [Fact]
    public void SelectGui_X64_PicksX64AssetAndManifest()
    {
        var sel = UpdateService.SelectGuiUpdateAsset(Assets(FullAssetList), Architecture.X64);

        Assert.EndsWith("/Deltempo.exe", sel.DownloadUrl, StringComparison.Ordinal);
        Assert.Equal("Deltempo.exe", sel.AssetName);
        Assert.NotNull(sel.ManifestUrl);
        Assert.Contains("update-manifest.json", sel.ManifestUrl!, StringComparison.Ordinal);
    }

    [Fact]
    public void SelectGui_Arm64_PicksArm64AssetWithoutManifest()
    {
        var sel = UpdateService.SelectGuiUpdateAsset(Assets(FullAssetList), Architecture.Arm64);

        Assert.EndsWith("/Deltempo-arm64.exe", sel.DownloadUrl, StringComparison.Ordinal);
        Assert.Equal("Deltempo-arm64.exe", sel.AssetName);
        Assert.Equal(90, sel.SizeBytes);
        // The signed manifest binds only the x64 artifact today; Arm64 uses checksums.
        Assert.Null(sel.ManifestUrl);
    }

    [Fact]
    public void SelectGui_PreferredMissing_NoCrossArchFallback()
    {
        string json = """
            { "assets": [
                { "name": "Deltempo-arm64.exe", "browser_download_url": "https://github.com/Beso1227/Deltempo/releases/download/v9/Deltempo-arm64.exe", "size": 90 }
            ] }
            """;

        var sel = UpdateService.SelectGuiUpdateAsset(Assets(json), Architecture.X64);

        Assert.Equal(string.Empty, sel.DownloadUrl);
    }

    [Fact]
    public void SelectGui_LegacyNameUsedOnlyWhenPreferredMissing()
    {
        string json = """
            { "assets": [
                { "name": "WinTempCleaner.exe", "browser_download_url": "https://github.com/Beso1227/Deltempo/releases/download/v9/WinTempCleaner.exe", "size": 80 }
            ] }
            """;

        var sel = UpdateService.SelectGuiUpdateAsset(Assets(json), Architecture.X64);

        Assert.EndsWith("/WinTempCleaner.exe", sel.DownloadUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void PreferredCliName_MatchesArchitecture()
    {
        Assert.Equal("deltempo_cli-arm64.exe", UpdateService.PreferredCliAssetName(Architecture.Arm64));
        Assert.Equal("deltempo_cli.exe", UpdateService.PreferredCliAssetName(Architecture.X64));
        Assert.Equal("Deltempo-arm64.exe", UpdateService.PreferredGuiAssetName(Architecture.Arm64));
    }

    [Theory]
    [InlineData("https://github.com/Beso1227/Deltempo/releases/download/v9/Deltempo-arm64.exe")]
    [InlineData("https://github.com/Beso1227/Deltempo/releases/download/v9/deltempo_cli-arm64.exe")]
    public void Arm64AssetUrls_PassDownloadValidation(string url)
    {
        Assert.True(UpdateSecurityValidator.IsValidDownloadUrl(url, out string reason), reason);
    }
}
