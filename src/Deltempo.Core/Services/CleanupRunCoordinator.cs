using System;
using System.Threading;

namespace WinTempCleaner.Services;

/// <summary>
/// The kind of cleanup operation holding the single process-wide run slot.
/// </summary>
public enum CleanupRunKind
{
    None = 0,
    AutoClean = 1,
    AiClean = 2
}

/// <summary>
/// A one-shot lease returned by <see cref="CleanupRunCoordinator.TryEnter(CleanupRunKind, out CleanupRunLease)"/>.
/// Disposing releases the slot only when the lease still owns it, so a stray double-dispose
/// cannot release a later run's lease.
/// </summary>
public readonly struct CleanupRunLease : IDisposable
{
    private readonly long _token;
    private readonly CleanupRunKind _kind;

    internal CleanupRunLease(CleanupRunKind kind, long token)
    {
        _kind = kind;
        _token = token;
    }

    /// <summary>The owner kind represented by this lease.</summary>
    public CleanupRunKind Kind => _token == 0 ? CleanupRunKind.None : _kind;

    /// <summary>True while this lease is still the active owner.</summary>
    public bool IsHeld => _token != 0 && CleanupRunCoordinator.IsCurrentToken(_token);

    public void Dispose() => CleanupRunCoordinator.Release(_token);
}

/// <summary>
/// Single atomic gate shared by every cleanup operation that can mutate files
/// (<see cref="AutoCleanService"/> sweeps and <c>AiCleanService</c> scans/executions).
/// </summary>
/// <remarks>
/// One packed 64-bit slot is the single source of truth: zero means free, anything else
/// encodes the owner kind and a unique acquisition generation. Both entrants perform one
/// <see cref="Interlocked.CompareExchange(ref long, long, long)"/> against zero, so no
/// interleaving can let an auto-clean and an AI Clean run at the same time, regardless of
/// arrival order. The slot also serialises against itself (two auto-clean timers or two AI
/// Clean runs), which replaces the per-service CAS guards and their cross-service pre-checks.
/// </remarks>
public static class CleanupRunCoordinator
{
    private const int KindBits = 8;
    private const long KindMask = (1L << KindBits) - 1;

    private static long _owner;
    private static long _generation;

    /// <summary>True while any cleanup run holds the slot.</summary>
    public static bool IsRunning() => Volatile.Read(ref _owner) != 0;

    /// <summary>True only while the slot is held by a run of <paramref name="kind"/>.</summary>
    public static bool IsRunning(CleanupRunKind kind)
    {
        if (kind == CleanupRunKind.None) return false;
        long owner = Volatile.Read(ref _owner);
        return owner != 0 && (CleanupRunKind)(owner & KindMask) == kind;
    }

    /// <summary>
    /// Attempts to acquire the exclusive run slot for <paramref name="kind"/>.
    /// Returns false immediately when any other run owns the slot.
    /// </summary>
    public static bool TryEnter(CleanupRunKind kind, out CleanupRunLease lease)
    {
        if (kind == CleanupRunKind.None)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), "A concrete cleanup run kind is required.");
        }

        while (true)
        {
            if (Volatile.Read(ref _owner) != 0)
            {
                lease = default;
                return false;
            }

            long generation = Interlocked.Increment(ref _generation);
            long token = (generation << KindBits) | (long)kind;
            if (token == 0)
            {
                // Wraparound after 2^55 acquisitions is theoretical; still never publish zero.
                continue;
            }

            if (Interlocked.CompareExchange(ref _owner, token, 0) == 0)
            {
                lease = new CleanupRunLease(kind, token);
                return true;
            }
        }
    }

    /// <summary>Convenience overload for callers that do not need the lease reference.</summary>
    public static bool TryEnter(CleanupRunKind kind) => TryEnter(kind, out _);

    internal static bool IsCurrentToken(long token) =>
        token != 0 && Volatile.Read(ref _owner) == token;

    internal static void Release(long token)
    {
        if (token != 0)
        {
            Interlocked.CompareExchange(ref _owner, 0, token);
        }
    }
}
