using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class AgentPlanTests : IDisposable
{
    private readonly string _sandboxDir;
    private readonly string _plansDir;

    public AgentPlanTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_AgentPlan_" + Guid.NewGuid().ToString("N"));
        _plansDir = Path.Combine(Path.GetTempPath(), "Deltempo_AgentPlans_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
        Directory.CreateDirectory(_plansDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        DeleteQuietly(_sandboxDir);
        DeleteQuietly(_plansDir);
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Best-effort sandbox cleanup.
        }
    }

    private string WriteOldFile(string name, int bytes = 128)
    {
        string path = Path.Combine(_sandboxDir, name);
        File.WriteAllBytes(path, new byte[bytes]);
        // Older than the 24h shield so the planner deems it eligible.
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-3));
        return path;
    }

    [Fact]
    public void CreatePlan_ReturnsCodeAndStoresOnlyItsHash()
    {
        WriteOldFile("junk.tmp");

        var created = AgentPlanService.CreatePlan(
            "test-scope", "Test Scope", new[] { _sandboxDir }, "test", plansDirectory: _plansDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(8, created.ConfirmationCode.Length);
        Assert.StartsWith("PLAN-", created.Record.PlanId, StringComparison.Ordinal);
        Assert.Equal(64, created.Record.ConfirmationHashHex.Length);
        Assert.NotEqual(created.ConfirmationCode, created.Record.ConfirmationHashHex);

        string stored = File.ReadAllText(Path.Combine(_plansDir, created.Record.PlanId + ".json"));
        Assert.DoesNotContain(created.ConfirmationCode, stored, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecutePlan_WrongCodeRefusesAndDeletesNothing()
    {
        string file = WriteOldFile("keep.tmp");
        var created = AgentPlanService.CreatePlan(
            "test-scope", "Test Scope", new[] { _sandboxDir }, "test", plansDirectory: _plansDir, cancellationToken: TestContext.Current.CancellationToken);

        var result = await AgentPlanService.ExecutePlanAsync(
            created.Record.PlanId, "WRONGCOD", "test", _plansDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Equal("BAD-CONFIRMATION", result.ErrorCode);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task ExecutePlan_CorrectCodeExecutesOnceThenRefusesReplay()
    {
        string file = WriteOldFile("junk.tmp");
        var created = AgentPlanService.CreatePlan(
            "test-scope", "Test Scope", new[] { _sandboxDir }, "test", plansDirectory: _plansDir, cancellationToken: TestContext.Current.CancellationToken);

        var first = await AgentPlanService.ExecutePlanAsync(
            created.Record.PlanId, created.ConfirmationCode, "test", _plansDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.Success, first.Error ?? first.ErrorCode);
        Assert.False(File.Exists(file));

        var replay = await AgentPlanService.ExecutePlanAsync(
            created.Record.PlanId, created.ConfirmationCode, "test", _plansDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(replay.Success);
        Assert.Equal("PLAN-CONSUMED", replay.ErrorCode);
    }

    [Fact]
    public async Task ExecutePlan_ExpiredPlanRefuses()
    {
        WriteOldFile("junk.tmp");
        var created = AgentPlanService.CreatePlan(
            "test-scope", "Test Scope", new[] { _sandboxDir }, "test",
            lifetime: TimeSpan.FromMilliseconds(1), plansDirectory: _plansDir, cancellationToken: TestContext.Current.CancellationToken);
        await Task.Delay(50, cancellationToken: TestContext.Current.CancellationToken);

        var result = await AgentPlanService.ExecutePlanAsync(
            created.Record.PlanId, created.ConfirmationCode, "test", _plansDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Equal("PLAN-EXPIRED", result.ErrorCode);
    }

    [Fact]
    public async Task ExecutePlan_UnknownPlanRefuses()
    {
        var result = await AgentPlanService.ExecutePlanAsync(
            "PLAN-DOESNOTEXIST", "ABCDEFGH", "test", _plansDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Equal("PLAN-NOT-FOUND", result.ErrorCode);
    }

    [Fact]
    public void GenerateConfirmationCode_IsEightUnambiguousChars()
    {
        for (int i = 0; i < 50; i++)
        {
            string code = AgentPlanService.GenerateConfirmationCode();
            Assert.Equal(8, code.Length);
            Assert.DoesNotContain("0", code, StringComparison.Ordinal);
            Assert.DoesNotContain("O", code, StringComparison.Ordinal);
            Assert.DoesNotContain("1", code, StringComparison.Ordinal);
        }
    }
}
