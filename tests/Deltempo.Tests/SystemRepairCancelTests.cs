using System.IO;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins kill-on-cancel in SystemRepairService.ExecuteProcessWithTelemetryAsync.
/// Previously, cancelling during the 200 ms poll delay threw
/// OperationCanceledException past the kill branch, so the "cancelled" elevated
/// child (DISM/SFC/CHKDSK) kept running indefinitely.
///
/// The child is a PowerShell heartbeat writer: after cancellation its file must
/// stop changing. (The earlier ping-process-table version raced parallel tests
/// that also spawn ping children.)
/// </summary>
public class SystemRepairCancelTests
{
    [Fact]
    public async Task CancelDuringExecution_KillsChildProcess()
    {
        string heartbeat = Path.Combine(
            Path.GetTempPath(), "deltempo-cancel-heartbeat-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            // Cancel only AFTER the heartbeat proves the child is running: under full-suite
            // parallel load a cold PowerShell start can exceed any fixed cancel delay,
            // which made this test flaky (cancel landing during startup is still a
            // correct kill - it just proves nothing).
            using var cts = new CancellationTokenSource();
            var canceller = Task.Run(async () =>
            {
                var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
                while (!File.Exists(heartbeat) && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(50).ConfigureAwait(false);
                }

                cts.Cancel();
            }, cancellationToken: TestContext.Current.CancellationToken);

            var result = await SystemRepairService.ExecuteProcessWithTelemetryAsync(
                "powershell.exe",
                $"-NoProfile -NonInteractive -Command \"while($true){{ [IO.File]::WriteAllText('{heartbeat}', [DateTime]::UtcNow.Ticks); Start-Sleep -Milliseconds 100 }}\"",
                RepairToolType.SfcScan,
                onOutput: null, onProgress: null,
                ct: cts.Token);
            await canceller;

            Assert.False(result.Success);
            Assert.Equal("Operation cancelled.", result.ErrorMessage);

            // The child must actually have run (heartbeat written) ...
            Assert.True(File.Exists(heartbeat), "Heartbeat child never wrote; the test child did not run.");

            // ... and must now be dead: give any in-flight write a grace beat, then
            // confirm the file stops changing.
            await Task.Delay(600, TestContext.Current.CancellationToken);
            DateTime stoppedAt = File.GetLastWriteTimeUtc(heartbeat);
            await Task.Delay(1500, TestContext.Current.CancellationToken);

            Assert.Equal(stoppedAt, File.GetLastWriteTimeUtc(heartbeat));
        }
        finally
        {
            try { File.Delete(heartbeat); } catch { }
        }
    }
}
