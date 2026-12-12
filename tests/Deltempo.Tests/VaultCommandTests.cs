using System.IO;
using System.Text.Json;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins the `deltempo vault` surface in front of UndoVaultService: list shows runs,
/// restore puts verified bytes back without overwriting, unknown run refuses.
/// </summary>
// Same collection as CliRunnerTests — see AskCommandTests: Console.Out is
// process-global and these suites redirect it across awaits.
[Collection("SettingsService")]
public class VaultCommandTests : IDisposable
{
    private readonly string _srcDir;
    private readonly string _vaultDir;

    public VaultCommandTests()
    {
        _srcDir = Path.Combine(Path.GetTempPath(), "Deltempo_VaultCmdSrc_" + Guid.NewGuid().ToString("N"));
        _vaultDir = Path.Combine(Path.GetTempPath(), "Deltempo_VaultCmdStore_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_srcDir);
        Directory.CreateDirectory(_vaultDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { Directory.Delete(_srcDir, recursive: true); } catch { }
        try { Directory.Delete(_vaultDir, recursive: true); } catch { }
    }

    private async Task<(int Exit, JsonDocument Doc)> RunJson(params string[] args)
    {
        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        int exit;
        try
        {
            exit = await CliRunner.RunAsync(args);
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        string json = writer.ToString();
        int start = json.IndexOf('{', StringComparison.Ordinal);
        Assert.True(start >= 0, $"No JSON in CLI output: {json}");
        return (exit, JsonDocument.Parse(json[start..]));
    }

    private async Task<string> ProtectOneFileAsync()
    {
        string file = Path.Combine(_srcDir, "precious.bin");
        File.WriteAllBytes(file, new byte[] { 4, 2, 4, 2 });
        var protect = await UndoVaultService.ProtectFilesAsync(new[] { file }, _vaultDir, configuredMaxBytes: 1_000_000);
        Assert.True(protect.Success, protect.Detail);
        File.Delete(file);
        return protect.Run!.RunId;
    }

    [Fact]
    public async Task VaultList_ShowsProtectedRun()
    {
        string runId = await ProtectOneFileAsync();

        var (exit, doc) = await RunJson("vault", "list", "--vault", _vaultDir, "--json");

        Assert.Equal(0, exit);
        Assert.Equal(1, doc.RootElement.GetProperty("count").GetInt32());
        Assert.Equal(runId, doc.RootElement.GetProperty("runs")[0].GetProperty("runId").GetString());
    }

    [Fact]
    public async Task VaultRestore_RestoresBytesAndReportsCounts()
    {
        string runId = await ProtectOneFileAsync();
        string restoredPath = Path.Combine(_srcDir, "precious.bin");

        var (exit, doc) = await RunJson("vault", "restore", runId, "--vault", _vaultDir, "--json");

        Assert.Equal(0, exit);
        Assert.Equal(1, doc.RootElement.GetProperty("restored").GetInt32());
        Assert.Equal(0, doc.RootElement.GetProperty("failed").GetInt32());
        Assert.Equal(new byte[] { 4, 2, 4, 2 }, File.ReadAllBytes(restoredPath));
    }

    [Fact]
    public async Task VaultRestore_UnknownRun_Refuses()
    {
        var (exit, doc) = await RunJson("vault", "restore", "PLAN-NOPE", "--vault", _vaultDir, "--json");

        Assert.Equal(1, exit);
        Assert.Equal("NOT-FOUND", doc.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task VaultRestore_ExistingTarget_IsSkippedNotOverwritten()
    {
        string runId = await ProtectOneFileAsync();
        string restoredPath = Path.Combine(_srcDir, "precious.bin");
        File.WriteAllBytes(restoredPath, new byte[] { 9, 9 });

        var (exit, doc) = await RunJson("vault", "restore", runId, "--vault", _vaultDir, "--json");

        Assert.Equal(0, exit);
        Assert.Equal(0, doc.RootElement.GetProperty("restored").GetInt32());
        Assert.Equal(1, doc.RootElement.GetProperty("skippedExisting").GetInt32());
        Assert.Equal(new byte[] { 9, 9 }, File.ReadAllBytes(restoredPath));
    }
}
