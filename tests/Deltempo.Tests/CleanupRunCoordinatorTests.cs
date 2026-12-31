using System;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Unit tests for the single process-wide cleanup gate shared by AutoClean and AI Clean.
/// </summary>
public class CleanupRunCoordinatorTests
{
    [Fact]
    public void TryEnter_AcquiresExclusiveSlot_AndDisposeReleases()
    {
        Assert.True(CleanupRunCoordinator.TryEnter(CleanupRunKind.AiClean, out CleanupRunLease lease));

        Assert.True(lease.IsHeld);
        Assert.Equal(CleanupRunKind.AiClean, lease.Kind);
        Assert.True(CleanupRunCoordinator.IsRunning());
        Assert.True(CleanupRunCoordinator.IsRunning(CleanupRunKind.AiClean));
        Assert.False(CleanupRunCoordinator.IsRunning(CleanupRunKind.AutoClean));
        Assert.False(CleanupRunCoordinator.IsRunning(CleanupRunKind.None));

        Assert.False(CleanupRunCoordinator.TryEnter(CleanupRunKind.AiClean, out CleanupRunLease sameKind));
        Assert.False(CleanupRunCoordinator.TryEnter(CleanupRunKind.AutoClean, out CleanupRunLease otherKind));
        Assert.False(sameKind.IsHeld);
        Assert.Equal(CleanupRunKind.None, sameKind.Kind);
        Assert.False(otherKind.IsHeld);

        lease.Dispose();

        Assert.False(lease.IsHeld);
        Assert.False(CleanupRunCoordinator.IsRunning());
        Assert.False(CleanupRunCoordinator.IsRunning(CleanupRunKind.AiClean));
        Assert.False(CleanupRunCoordinator.IsRunning(CleanupRunKind.AutoClean));

        // The slot is reusable after release.
        Assert.True(CleanupRunCoordinator.TryEnter(CleanupRunKind.AutoClean, out CleanupRunLease next));
        using (next)
        {
            Assert.True(next.IsHeld);
            Assert.True(CleanupRunCoordinator.IsRunning(CleanupRunKind.AutoClean));
            Assert.False(CleanupRunCoordinator.IsRunning(CleanupRunKind.AiClean));
        }

        Assert.False(CleanupRunCoordinator.IsRunning());
    }

    [Fact]
    public void TryEnter_BothOrderings_BlockSecondEntrant()
    {
        // AI Clean first, AutoClean second.
        Assert.True(CleanupRunCoordinator.TryEnter(CleanupRunKind.AiClean, out CleanupRunLease aiLease));
        Assert.False(CleanupRunCoordinator.TryEnter(CleanupRunKind.AutoClean));
        aiLease.Dispose();
        Assert.False(CleanupRunCoordinator.IsRunning());

        // AutoClean first, AI Clean second.
        Assert.True(CleanupRunCoordinator.TryEnter(CleanupRunKind.AutoClean, out CleanupRunLease autoLease));
        Assert.False(CleanupRunCoordinator.TryEnter(CleanupRunKind.AiClean));
        autoLease.Dispose();
        Assert.False(CleanupRunCoordinator.IsRunning());
    }

    [Fact]
    public void Lease_DoubleDispose_DoesNotReleaseLaterOwner()
    {
        Assert.True(CleanupRunCoordinator.TryEnter(CleanupRunKind.AiClean, out CleanupRunLease first));
        first.Dispose();
        first.Dispose(); // stale lease must not touch the slot

        Assert.True(CleanupRunCoordinator.TryEnter(CleanupRunKind.AutoClean, out CleanupRunLease second));
        first.Dispose(); // stale lease disposed again while second owns the slot

        Assert.True(second.IsHeld);
        Assert.True(CleanupRunCoordinator.IsRunning(CleanupRunKind.AutoClean));
        second.Dispose();
        Assert.False(CleanupRunCoordinator.IsRunning());
    }

    [Fact]
    public void TryEnter_NoneKind_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CleanupRunCoordinator.TryEnter(CleanupRunKind.None));
    }

    [Fact]
    public async Task StressLoop_NeverAllowsTwoOwners()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        int activeOwners = 0;
        int maxActiveOwners = 0;
        int acquisitions = 0;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);

        Task Worker(CleanupRunKind kind) => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                if (!CleanupRunCoordinator.TryEnter(kind, out CleanupRunLease lease))
                {
                    Thread.SpinWait(20);
                    continue;
                }

                try
                {
                    int now = Interlocked.Increment(ref activeOwners);
                    InterlockedMax(ref maxActiveOwners, now);
                    Interlocked.Increment(ref acquisitions);
                    Thread.SpinWait(50);
                    Interlocked.Decrement(ref activeOwners);
                }
                finally
                {
                    lease.Dispose();
                }
            }
        }, ct);

        Task[] workers =
        {
            Worker(CleanupRunKind.AutoClean),
            Worker(CleanupRunKind.AiClean),
            Worker(CleanupRunKind.AutoClean),
            Worker(CleanupRunKind.AiClean)
        };

        await Task.Delay(150, ct);
        stop.Cancel();
        await Task.WhenAll(workers);

        Assert.True(acquisitions > 0);
        Assert.Equal(1, maxActiveOwners);
        Assert.False(CleanupRunCoordinator.IsRunning());
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current = Volatile.Read(ref target);
        while (value > current)
        {
            int original = Interlocked.CompareExchange(ref target, value, current);
            if (original == current) return;
            current = original;
        }
    }
}
