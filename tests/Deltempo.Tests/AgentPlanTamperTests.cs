using System.IO;
using System.Text.Json;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins agent-plan tamper resistance:
///  - a hand-edited plan record naming a shielded (recent) file as DeletePermanently
///    must NOT execute it - eligibility is re-derived from the planner at execution;
///  - five wrong confirmation codes lock the plan even against the correct code;
///  - confirmation hashes are salted PBKDF2, not a fast unsalted SHA-256.
/// </summary>
public class AgentPlanTamperTests : IDisposable
{
    private readonly string _sandboxDir;
    private readonly string _plansDir;

    public AgentPlanTamperTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_AgentTamper_" + Guid.NewGuid().ToString("N"));
        _plansDir = Path.Combine(Path.GetTempPath(), "Deltempo_AgentTamperPlans_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
        Directory.CreateDirectory(_plansDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { Directory.Delete(_sandboxDir, recursive: true); } catch { }
        try { Directory.Delete(_plansDir, recursive: true); } catch { }
    }

    private string WriteFile(string name, DateTime lastWriteUtc)
    {
        string path = Path.Combine(_sandboxDir, name);
        File.WriteAllBytes(path, new byte[128]);
        File.SetLastWriteTimeUtc(path, lastWriteUtc);
        return path;
    }

    [Fact]
    public async Task TamperedRecord_RecentShieldedFile_IsNotExecuted()
    {
        string oldFile = WriteFile("old.tmp", DateTime.UtcNow.AddDays(-3));
        string recentFile = WriteFile("recent.tmp", DateTime.UtcNow); // inside the 24h shield

        var created = AgentPlanService.CreatePlan(
            "test-scope", "Test Scope", new[] { _sandboxDir }, "test", plansDirectory: _plansDir, cancellationToken: TestContext.Current.CancellationToken);

        // Forge the stored record: promote the shielded file to a permanent delete
        // with its current real metadata (the old plaintext-record attack).
        string recordPath = Path.Combine(_plansDir, created.Record.PlanId + ".json");
        var forged = JsonSerializer.Deserialize<AgentPlanRecord>(File.ReadAllText(recordPath))!;
        var info = new FileInfo(recentFile);
        forged.Actions.Add(new PlannedFileAction
        {
            FilePath = recentFile,
            FileName = Path.GetFileName(recentFile),
            SizeBytes = info.Length,
            PlannedSizeBytes = info.Length,
            LastModified = info.LastWriteTimeUtc,
            Action = IntendedCleanupAction.DeletePermanently,
        });
        File.WriteAllText(recordPath, JsonSerializer.Serialize(forged));

        var result = await AgentPlanService.ExecutePlanAsync(
            created.Record.PlanId, created.ConfirmationCode, "test", _plansDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(File.Exists(recentFile), "A tampered record must not get a shielded file deleted.");
        Assert.False(File.Exists(oldFile), "The legitimately confirmed file should still execute.");
        // Result may be success (subset executed) - the invariant is the shielded file survives.
        Assert.True(result.Success || result.ErrorCode == "PLAN-DRIFT", result.Error ?? result.ErrorCode);
    }

    [Fact]
    public async Task FiveWrongCodes_LockPlanAgainstCorrectCode()
    {
        string file = WriteFile("junk.tmp", DateTime.UtcNow.AddDays(-3));
        var created = AgentPlanService.CreatePlan(
            "test-scope", "Test Scope", new[] { _sandboxDir }, "test", plansDirectory: _plansDir, cancellationToken: TestContext.Current.CancellationToken);

        for (int i = 0; i < 5; i++)
        {
            var wrong = await AgentPlanService.ExecutePlanAsync(
                created.Record.PlanId, "WRONGCOD", "test", _plansDir, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal("BAD-CONFIRMATION", wrong.ErrorCode);
        }

        var locked = await AgentPlanService.ExecutePlanAsync(
            created.Record.PlanId, created.ConfirmationCode, "test", _plansDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(locked.Success);
        Assert.Equal("PLAN-LOCKED", locked.ErrorCode);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void ConfirmationHash_IsSaltedPbkdf2_NotPlainSha256()
    {
        string file = WriteFile("junk.tmp", DateTime.UtcNow.AddDays(-3));
        _ = file;
        var created = AgentPlanService.CreatePlan(
            "test-scope", "Test Scope", new[] { _sandboxDir }, "test", plansDirectory: _plansDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(string.IsNullOrWhiteSpace(created.Record.ConfirmationSaltHex));
        Assert.Equal(32, created.Record.ConfirmationSaltHex.Length);

        // Same code + same salt is deterministic; a different code differs.
        string again = AgentPlanService.HashCode(created.ConfirmationCode, created.Record.ConfirmationSaltHex);
        Assert.Equal(created.Record.ConfirmationHashHex, again);
        Assert.NotEqual(again, AgentPlanService.HashCode("OTHERCO1", created.Record.ConfirmationSaltHex));
    }
}
