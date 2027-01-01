using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using WinTempCleaner.Core.Diagnostics;

namespace WinTempCleaner.Services;

public enum AppThemeMode
{
    Dark,
    Light,
    System
}

public enum AiCacheRetentionMode
{
    Never,
    Days7,
    Days30,
    Days90
}

/// <summary>One folder size budget: warn (and project a breach) past this many bytes.</summary>
public sealed class FolderBudgetSetting
{
    public string Path { get; set; } = string.Empty;
    public long LimitBytes { get; set; }
}

public class AppSettings
{
    public bool MinimizeToTray { get; set; } = true;
    public bool EnableAutoPilot { get; set; } = true;
    public int AutoCleanIntervalHours { get; set; } = 12;
    public bool AutoCleanNotify { get; set; } = true;
    public bool IsDarkMode { get; set; } = true;

    /// <summary>Dark, Light, or follow the Windows app-mode setting.</summary>
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.Dark;
    public bool SoundEnabled { get; set; } = true;
    public bool CheckUpdatesOnStartup { get; set; } = true;
    public string Language { get; set; } = "en";

    /// <summary>
    /// Local-only diagnostic log. On by default so a bug can be diagnosed without a
    /// reproduction dance; turning it off stops new events, it does not erase old ones.
    /// Nothing is ever uploaded.
    /// </summary>
    public bool DiagnosticLoggingEnabled { get; set; } = true;

    /// <summary>
    /// Include the recent (redacted) log tail in copied diagnostic
    /// bundles. On by default: it is usually what makes a report
    /// actionable. Turning it off still captures the exception.
    /// </summary>
    public bool DiagnosticIncludeLogTail { get; set; } = true;

    /// <summary>How many incident bundles to keep locally (oldest pruned first).</summary>
    public int DiagnosticMaxBundlesKept { get; set; } = 20;
    public bool SendToRecycleBin { get; set; } = false;
    public bool LowDiskAlertEnabled { get; set; } = true;
    public int LowDiskAlertThresholdGb { get; set; } = 10;
    public bool EnableShellContextMenu { get; set; } = false;
    public bool EnableWeeklyScheduledTask { get; set; } = false;

    // ─── Memory Optimizer (WinMemoryCleaner integration) ──────────────────
    public bool MemoryAutoOptimizeEnabled { get; set; } = false;
    public int MemoryAutoOptimizeIntervalHours { get; set; } = 4;
    public int MemoryAutoOptimizeFreeRamThresholdPercent { get; set; } = 30;
    public bool MemoryShowInTray { get; set; } = true;
    public bool MemoryAlwaysOnTop { get; set; } = false;
    public bool MemoryCompactMode { get; set; } = false;
    public string MemoryGlobalHotkey { get; set; } = "CTRL+SHIFT+M";
    public bool MemoryCloseToTray { get; set; } = true;
    public bool MemoryShowNotifications { get; set; } = true;

    /// <summary>
    /// User process names (with or without .exe) whose working sets are never
    /// trimmed by the RAM engine or Smart Clean. Complements the built-in
    /// protected-process list with user-pinned exclusions.
    /// </summary>
    public List<string> TrimExcludedProcessNames { get; set; } = new();

    // ─── Update Tracking & Configuration ──────────────────────────────────
    public string DismissedVersion { get; set; } = string.Empty;
    public string UpdateChannel { get; set; } = "Stable";
    public int UpdateCheckFrequencyDays { get; set; } = 1;
    public bool AutoDownloadUpdates { get; set; } = false;
    public string LastUpdateCheckTimestamp { get; set; } = string.Empty;

    // ─── AI & Online File Intelligence ──────────────────────────────────
    public bool EnableOnlineAiSafety { get; set; } = false;

    /// <summary>
    /// Automatically drop stored AI file reports older than this. 30 days is the default:
    /// older verdicts describe a file that has usually changed, while shorter windows waste
    /// paid/restricted API calls and longer windows keep stale safety answers.
    /// </summary>
    public AiCacheRetentionMode AiCacheRetention { get; set; } = AiCacheRetentionMode.Days30;
    public string AiProvider { get; set; } = "BuiltIn"; // Provider ids come from AiModelCatalog.GetProviderOptions().

    /// <summary>
    /// The key of the currently selected provider, mirrored from <see cref="AiApiKeys"/>
    /// on save. Kept for older builds that only know this single field; new code must
    /// call <see cref="GetAiApiKey"/> so a provider switch cannot reuse another
    /// provider's credential.
    /// </summary>
    public string AiApiKey { get; set; } = string.Empty;

    /// <summary>
    /// One key per provider. A single shared field meant switching Gemini to Groq sent
    /// the Gemini key to Groq, which answered 401 and looked like "AI is broken".
    /// </summary>
    public Dictionary<string, string> AiApiKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string AiModelName { get; set; } = string.Empty;
    public string AiOllamaEndpoint { get; set; } = "http://localhost:11434"; // DevSkim: ignore DS162092
    public bool AutoQueryAiForLargeFiles { get; set; } = false;

    // ─── Vendor Telemetry snapshot (restore originals) ─────────────────────
    /// <summary>
    /// Exact pre-change state of every service/task the telemetry tool has disabled,
    /// captured on first apply and never overwritten until a restore consumes it.
    /// Empty means no telemetry change is currently outstanding.
    /// </summary>
    public List<TelemetrySnapshotEntry> VendorTelemetrySnapshot { get; set; } = new();

    /// <summary>
    /// The key for <paramref name="provider"/> (defaults to the selected provider).
    /// Falls back to the legacy single <see cref="AiApiKey"/> only for the provider it
    /// was actually entered for, so a pre-upgrade settings file keeps working without
    /// handing one provider's secret to another.
    /// </summary>
    public string GetAiApiKey(string? provider = null)
    {
        string target = string.IsNullOrWhiteSpace(provider) ? AiProvider : provider.Trim();

        if (AiApiKeys != null &&
            !string.IsNullOrWhiteSpace(target) &&
            AiApiKeys.TryGetValue(target, out string? stored) &&
            !string.IsNullOrWhiteSpace(stored))
        {
            return stored;
        }

        bool legacyBelongsToTarget = string.IsNullOrWhiteSpace(AiProvider) ||
            string.Equals(AiProvider, target, StringComparison.OrdinalIgnoreCase);

        return legacyBelongsToTarget && !string.IsNullOrWhiteSpace(AiApiKey)
            ? AiApiKey
            : string.Empty;
    }

    /// <summary>
    /// Stores or removes the key for <paramref name="provider"/>. An empty key removes
    /// the entry, which is how the settings surface implements "forget this key".
    /// </summary>
    public void SetAiApiKey(string? provider, string? apiKey)
    {
        string target = string.IsNullOrWhiteSpace(provider) ? "BuiltIn" : provider.Trim();
        AiApiKeys ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            AiApiKeys.Remove(target);
        }
        else
        {
            AiApiKeys[target] = apiKey.Trim();
        }

        // Keep the legacy mirror in step with the selected provider.
        if (string.Equals(target, AiProvider, StringComparison.OrdinalIgnoreCase))
        {
            AiApiKey = string.IsNullOrWhiteSpace(apiKey) ? string.Empty : apiKey.Trim();
        }
    }

    // ─── Custom Exclusions & Advanced Maintenance ──────────────────────────
    public List<string> CustomPathExclusions { get; set; } = new();
    public List<string> CustomExtensionExclusions { get; set; } = new();
    public bool AggressiveEmptyFolderPrune { get; set; } = true;
    public bool AutoCleanOnIdle { get; set; } = false;
    public int AutoCleanIdleMinutes { get; set; } = 15;
    public bool UndoVaultEnabled { get; set; } = false;
    public long UndoVaultMaxBytes { get; set; } = 0;
    public int UndoVaultRetentionDays { get; set; } = 30;
    public List<FolderBudgetSetting> FolderBudgets { get; set; } = new();
    public bool UseMftTurboScan { get; set; } = false;
    public bool AutoCleanPreviewFirstRun { get; set; } = true;
    public long AutoCleanMaxBytesPerRun { get; set; } = 0;
    public long AutoCleanMaxBytesPerWeek { get; set; } = 0;
    public long AutoCleanAskAboveBytes { get; set; } = 0;
}

public static class SettingsService
{
    private static readonly string DefaultSettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Deltempo", "settings.json");

    private static string _settingsFile = DefaultSettingsFile;
    private static AppSettings _current = new();
    private static bool _loaded;

    public static AppSettings Current
    {
        get
        {
            EnsureLoaded();
            return _current;
        }
    }

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        LoadSettingsCore();
    }

    /// <summary>Absolute path of the settings file currently in use (test seam guard).</summary>
    internal static string ActiveSettingsFilePath => _settingsFile;

    /// <summary>
    /// Redirects the settings store to an isolated file for the test process. The suite
    /// calls this from a module initializer before any test touches SettingsService, so no
    /// test ever reads or writes the developer's real settings.json.
    /// </summary>
    internal static void InitializeForTests(string settingsFilePath)
    {
        if (string.IsNullOrWhiteSpace(settingsFilePath))
        {
            throw new ArgumentException("A settings file path is required.", nameof(settingsFilePath));
        }

        _settingsFile = Path.GetFullPath(settingsFilePath);
        _current = new AppSettings();
        _loaded = true;
        LoadSettingsCore();
    }

    public static void Update(Action<AppSettings> apply)
    {
        if (apply == null) return;
        EnsureLoaded();
        apply(_current);
        SaveSettings();
    }

    public static void LoadSettings()
    {
        _loaded = true;
        LoadSettingsCore();
    }

    private static void LoadSettingsCore()
    {
        try
        {
            AppSettings? loaded = SettingsFileStore.Load(_settingsFile);

            if (loaded != null)
            {
                Normalize(loaded);

                // Upgrade the old IsDarkMode boolean: a false value meant Light.
                // A missing ThemeMode deserializes as Dark (the enum default).
                if (loaded.ThemeMode == AppThemeMode.Dark && !loaded.IsDarkMode)
                    loaded.ThemeMode = AppThemeMode.Light;

                // Secrets are DPAPI-protected on disk and plaintext only in memory.
                string rawKey = loaded.AiApiKey;
                bool legacyPlaintextKey = !string.IsNullOrEmpty(rawKey) &&
                                          !SettingsSecretProtector.IsProtected(rawKey);
                if (!legacyPlaintextKey && loaded.AiApiKeys != null)
                {
                    foreach (string value in loaded.AiApiKeys.Values)
                    {
                        if (!string.IsNullOrEmpty(value) && !SettingsSecretProtector.IsProtected(value))
                        {
                            legacyPlaintextKey = true;
                            break;
                        }
                    }
                }
                loaded.AiApiKey = SettingsSecretProtector.Unprotect(rawKey);
                loaded.AiApiKeys = UnprotectAiKeys(loaded.AiApiKeys);
                MigrateLegacyAiKey(loaded);

                _current = loaded;

                // One-time migration: re-persist legacy plaintext keys in DPAPI form
                // so plaintext stops existing on disk immediately after upgrade.
                if (legacyPlaintextKey)
                {
                    SaveSettings();
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
        }
    }

    public static void SaveSettings()
    {
        EnsureLoaded();
        try
        {
            Normalize(_current);

            // Keep the legacy boolean in step with the three-way theme choice so older
            // builds and the CLI still see the effective value.
            _current.IsDarkMode = ThemeService.IsDarkForMode(_current.ThemeMode);

            // Keep the legacy single field pointing at the selected provider's key so an
            // older build opening this file still finds a usable credential, and so the
            // field can never hold one provider's secret while another is selected.
            _current.AiApiKey = _current.GetAiApiKey(_current.AiProvider);

            var snapshot = _current;

            // Encrypt secrets at the persistence boundary: plaintext never touches disk.
            var persisted = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(snapshot));
            if (persisted == null) return;

            persisted.AiApiKey = SettingsSecretProtector.Protect(persisted.AiApiKey);
            persisted.AiApiKeys = ProtectAiKeys(persisted.AiApiKeys);

            string json = JsonSerializer.Serialize(persisted, new JsonSerializerOptions { WriteIndented = true });
            SettingsFileStore.SaveAtomic(_settingsFile, json);

            // Non-secret settings identity only: never write a key into diagnostics.
            LiveDiagnostics.Event("settings", "saved", new
            {
                provider = _current.AiProvider,
                model = _current.AiModelName,
                onlineAi = _current.EnableOnlineAiSafety,
                diagnostics = _current.DiagnosticLoggingEnabled
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
        }
    }

    /// <summary>
    /// Moves a pre-upgrade single key into the per-provider map so the provider it was
    /// entered for keeps working, and so switching providers no longer sends it
    /// everywhere. Idempotent: a settings file that already has the entry is untouched.
    /// </summary>
    private static void MigrateLegacyAiKey(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.AiApiKey))
        {
            return;
        }

        settings.AiApiKeys ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string provider = string.IsNullOrWhiteSpace(settings.AiProvider) ? "BuiltIn" : settings.AiProvider;

        if (!settings.AiApiKeys.ContainsKey(provider))
        {
            settings.AiApiKeys[provider] = settings.AiApiKey;
        }
    }

    private static Dictionary<string, string> ProtectAiKeys(Dictionary<string, string>? keys)
    {
        var protectedKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (keys == null)
        {
            return protectedKeys;
        }

        foreach (var pair in keys)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))
            {
                continue;
            }

            protectedKeys[pair.Key.Trim()] = SettingsSecretProtector.Protect(pair.Value);
        }

        return protectedKeys;
    }

    private static Dictionary<string, string> UnprotectAiKeys(Dictionary<string, string>? keys)
    {
        var plaintextKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (keys == null)
        {
            return plaintextKeys;
        }

        foreach (var pair in keys)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))
            {
                continue;
            }

            plaintextKeys[pair.Key.Trim()] = SettingsSecretProtector.Unprotect(pair.Value);
        }

        return plaintextKeys;
    }

    private static void Normalize(AppSettings settings)
    {
        settings.AutoCleanIntervalHours = Math.Clamp(settings.AutoCleanIntervalHours, 1, 168);
        settings.LowDiskAlertThresholdGb = Math.Clamp(settings.LowDiskAlertThresholdGb, 1, 500);
        settings.MemoryAutoOptimizeIntervalHours = Math.Clamp(settings.MemoryAutoOptimizeIntervalHours, 1, 72);
        settings.MemoryAutoOptimizeFreeRamThresholdPercent = Math.Clamp(settings.MemoryAutoOptimizeFreeRamThresholdPercent, 5, 95);
        settings.AutoCleanIdleMinutes = Math.Clamp(settings.AutoCleanIdleMinutes, 1, 120);
        settings.DiagnosticMaxBundlesKept = Math.Clamp(settings.DiagnosticMaxBundlesKept, 1, 100);
        settings.CustomPathExclusions ??= new List<string>();
        settings.CustomExtensionExclusions ??= new List<string>();
        settings.TrimExcludedProcessNames ??= new List<string>();
        settings.FolderBudgets ??= new List<FolderBudgetSetting>();
        settings.FolderBudgets.RemoveAll(b => b == null || string.IsNullOrWhiteSpace(b.Path) || b.LimitBytes <= 0);
        settings.UndoVaultRetentionDays = Math.Clamp(settings.UndoVaultRetentionDays, 1, 365);
        settings.UndoVaultMaxBytes = Math.Max(0, settings.UndoVaultMaxBytes);
        settings.AutoCleanMaxBytesPerRun = Math.Max(0, settings.AutoCleanMaxBytesPerRun);
        settings.AutoCleanMaxBytesPerWeek = Math.Max(0, settings.AutoCleanMaxBytesPerWeek);
        settings.AutoCleanAskAboveBytes = Math.Max(0, settings.AutoCleanAskAboveBytes);

        // System.Text.Json rebuilds the dictionary with its default comparer, so the
        // case-insensitive one declared on the property does not survive a round trip.
        // Rebuild here so "gemini" and "Gemini" cannot become two different keys.
        var normalizedKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (settings.AiApiKeys != null)
        {
            foreach (var pair in settings.AiApiKeys)
            {
                if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
                {
                    normalizedKeys[pair.Key.Trim()] = pair.Value.Trim();
                }
            }
        }
        settings.AiApiKeys = normalizedKeys;

        WinTempCleaner.Core.Safety.ProtectionPolicy.SetCustomExclusions(settings.CustomPathExclusions, settings.CustomExtensionExclusions);
    }
}
