namespace WinTempCleaner.Services;

/// <summary>
/// Runs a callback on the UI thread of whichever UI framework is hosting these shared
/// services.
///
/// The services used to hard-code WPF (<c>System.Windows.Application.Current.Dispatcher</c>).
/// Under a headless host that property is null, so the fallback ran the callback inline on
/// a worker thread and property changes were rejected before they landed - every scanned
/// target kept its 0 B placeholder.
///
/// The host installs its own marshaler once at startup. With no host installed the callback
/// runs inline, which is what the CLI and the test suite rely on.
/// </summary>
public static class UiDispatcher
{
    private static Action<Action>? _invoker;

    /// <summary>
    /// Installs the host's UI-thread marshaler. Call once, from the UI thread.
    /// </summary>
    public static void Install(Action<Action> invoker)
    {
        ArgumentNullException.ThrowIfNull(invoker);

        _invoker = invoker;
    }

    /// <summary>
    /// Runs <paramref name="action"/> on the host UI thread, or inline when no host has
    /// installed a marshaler.
    ///
    /// The marshaler is synchronous on purpose: callers read the value back immediately
    /// afterwards (CleanFolderAsync adjusts <c>folder.SizeBytes</c> based on its own
    /// notification), so queuing the work and returning would race them. WPF's
    /// Dispatcher.Invoke behaved the same way.
    /// </summary>
    public static void Invoke(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        Action<Action>? invoker = _invoker;
        if (invoker is null)
        {
            action();
            return;
        }

        invoker(action);
    }
}
