using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class SteamLibraryTests : IDisposable
{
    private readonly string _sandboxDir;
    private readonly string _steamRoot;
    private readonly string _lib2;

    public SteamLibraryTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_Steam_" + Guid.NewGuid().ToString("N"));
        _steamRoot = Path.Combine(_sandboxDir, "Steam");
        _lib2 = Path.Combine(_sandboxDir, "SteamLibrary");

        string RootApps = Path.Combine(_steamRoot, "steamapps");
        string Lib2Apps = Path.Combine(_lib2, "steamapps");
        Directory.CreateDirectory(RootApps);
        Directory.CreateDirectory(Lib2Apps);

        File.WriteAllText(
            Path.Combine(RootApps, "libraryfolders.vdf"),
            $@"""libraryfolders""
{{
    ""0"" {{ ""path"" ""{_steamRoot}"" }}
    ""1"" {{ ""path"" ""{_lib2}"" }}
    // a comment line
    ""2"" {{ ""path"" ""Z:\\no-such-drive\\SteamLibrary"" }}
}}");

        WriteManifest(RootApps, "730", "Counter-Strike 2", "Counter-Strike Global Offensive", "9000");
        WriteManifest(Lib2Apps, "570", "Dota 2", "dota 2 beta", "12345");

        WriteSizedFile(Path.Combine(RootApps, "common", "Counter-Strike Global Offensive", "game.bin"), 200);
        WriteSizedFile(Path.Combine(RootApps, "shadercache", "730", "shader.bin"), 30);
        WriteSizedFile(Path.Combine(Lib2Apps, "common", "dota 2 beta", "game.bin"), 100);
        WriteSizedFile(Path.Combine(Lib2Apps, "shadercache", "570", "shader.bin"), 40);
        WriteSizedFile(Path.Combine(Lib2Apps, "workshop", "content", "570", "mod.bin"), 25);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            if (Directory.Exists(_sandboxDir))
            {
                Directory.Delete(_sandboxDir, recursive: true);
            }
        }
        catch
        {
            // Best-effort sandbox cleanup.
        }
    }

    private static void WriteManifest(string appsDir, string appId, string name, string installDir, string sizeOnDisk)
    {
        File.WriteAllText(
            Path.Combine(appsDir, $"appmanifest_{appId}.acf"),
            $@"""AppState""
{{
    ""appid"" ""{appId}""
    ""name"" ""{name}""
    ""installdir"" ""{installDir}""
    ""SizeOnDisk"" ""{sizeOnDisk}""
}}");
    }

    private static void WriteSizedFile(string path, int bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
    }

    [Fact]
    public async Task Scan_DiscoversLibrariesGamesAndMeasuredSplits()
    {
        var result = await SteamLibraryService.ScanSteamAsync(_steamRoot, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, result.LibraryPaths.Count);
        Assert.Equal(2, result.Games.Count);

        var dota = result.Games.Single(g => g.AppId == "570");
        Assert.Equal("Dota 2", dota.Name);
        Assert.Equal(12345, dota.ReportedSizeBytes);
        Assert.Equal(100, dota.MeasuredInstallBytes);
        Assert.Equal(40, dota.ShaderCacheBytes);
        Assert.Equal(25, dota.WorkshopBytes);
        Assert.EndsWith(Path.Combine("shadercache", "570"), dota.ShaderCachePath);

        var cs2 = result.Games.Single(g => g.AppId == "730");
        Assert.Equal(200, cs2.MeasuredInstallBytes);
        Assert.Equal(30, cs2.ShaderCacheBytes);
        Assert.Null(cs2.WorkshopBytes);
    }

    [Fact]
    public async Task Scan_MissingSecondLibraryIsSkippedSilently()
    {
        var result = await SteamLibraryService.ScanSteamAsync(_steamRoot, cancellationToken: TestContext.Current.CancellationToken);

        Assert.DoesNotContain(result.LibraryPaths, p => p.Contains("no-such-drive"));
        Assert.Equal(2, result.Games.Count);
    }

    [Fact]
    public async Task Scan_NonexistentRootReturnsEmptyWithNote()
    {
        string missing = Path.Combine(_sandboxDir, "no-steam-here");

        var result = await SteamLibraryService.ScanSteamAsync(missing, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(result.Games);
        Assert.NotEmpty(result.Notes);
    }

    [Fact]
    public async Task Scan_WithoutMeasuringStillReportsManifestData()
    {
        var result = await SteamLibraryService.ScanSteamAsync(_steamRoot, measure: false, cancellationToken: TestContext.Current.CancellationToken);

        var dota = result.Games.Single(g => g.AppId == "570");
        Assert.Equal(12345, dota.ReportedSizeBytes);
        Assert.Null(dota.MeasuredInstallBytes);
        Assert.Null(dota.ShaderCacheBytes);
    }

    [Fact]
    public async Task Scan_MalformedLibraryFolders_FallsBackToMainLibraryWithNote()
    {
        string root = Path.Combine(_sandboxDir, "SteamBroken");
        string apps = Path.Combine(root, "steamapps");
        Directory.CreateDirectory(apps);
        File.WriteAllText(Path.Combine(apps, "libraryfolders.vdf"), "\"libraryfolders\" {{{ unbalanced");
        WriteManifest(apps, "730", "Counter-Strike 2", "Counter-Strike Global Offensive", "9000");

        var result = await SteamLibraryService.ScanSteamAsync(root, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Single(result.Games);
        Assert.Contains(result.Notes, n => n.Contains("could not be parsed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Scan_MalformedAppManifest_SkipsOnlyThatGame()
    {
        string root = Path.Combine(_sandboxDir, "SteamPartial");
        string apps = Path.Combine(root, "steamapps");
        Directory.CreateDirectory(apps);
        WriteManifest(apps, "570", "Dota 2", "dota 2 beta", "12345");
        File.WriteAllText(Path.Combine(apps, "appmanifest_730.acf"), "\"AppState\" {{{ broken");

        var result = await SteamLibraryService.ScanSteamAsync(root, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Single(result.Games);
        Assert.Equal("570", result.Games[0].AppId);
    }
}
