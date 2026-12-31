using System;
using WinTempCleaner.Services;

namespace WinTempCleaner.Core.AiClean;

/// <summary>
/// Immutable snapshot of the AI configuration used by one AI Clean operation. API keys
/// are held only in memory and deliberately excluded from ToString/records.
/// </summary>
public sealed class AiCleanAiSettings
{
    public bool Enabled { get; init; }
    public bool ConsentGranted { get; init; }
    public string Provider { get; init; } = "BuiltIn";
    public string ModelName { get; init; } = string.Empty;
    public string ApiKey { get; init; } = string.Empty;
    public string OllamaEndpoint { get; init; } = string.Empty;
    public bool SendToRecycleBin { get; init; }

    public static AiCleanAiSettings FromSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new AiCleanAiSettings
        {
            Enabled = settings.EnableOnlineAiSafety,
            ConsentGranted = settings.AiCleanConsentGranted,
            Provider = settings.AiProvider ?? string.Empty,
            ModelName = settings.AiModelName ?? string.Empty,
            ApiKey = settings.GetAiApiKey(settings.AiProvider),
            OllamaEndpoint = settings.AiOllamaEndpoint ?? string.Empty,
            SendToRecycleBin = settings.SendToRecycleBin
        };
    }

    /// <summary>
    /// Determines whether an online model call is allowed. A missing consent is reported
    /// separately from a disabled master switch so the UI can explain the gate.
    /// </summary>
    public AiCleanAiAvailability GetAvailability(out string explanation)
    {
        if (!ConsentGranted)
        {
            explanation = LocalizationService.Get("AiCleanAvailabilityConsentRequired");
            return AiCleanAiAvailability.ConsentRequired;
        }

        if (!Enabled)
        {
            explanation = LocalizationService.Get("AiCleanAvailabilityDisabled");
            return AiCleanAiAvailability.Disabled;
        }

        string provider = string.IsNullOrWhiteSpace(Provider) ? "BuiltIn" : Provider.Trim();
        if (provider.Equals("BuiltIn", StringComparison.OrdinalIgnoreCase))
        {
            explanation = LocalizationService.Get("AiCleanAvailabilityBuiltIn");
            return AiCleanAiAvailability.BuiltInProvider;
        }

        if (!AiModelCatalog.TryGetProvider(provider, out _))
        {
            explanation = LocalizationService.Get("AiCleanAvailabilityUnknownProvider");
            return AiCleanAiAvailability.InvalidSettings;
        }

        var issues = AiSettingsValidator.Validate(
            provider: provider,
            apiKey: ApiKey,
            ollamaEndpoint: OllamaEndpoint,
            modelName: ModelName,
            onlineAiEnabled: true,
            autoQueryLargeFiles: false);

        if (!AiSettingsValidator.IsValid(issues))
        {
            explanation = AiSettingsValidator.Describe(issues);
            return AiCleanAiAvailability.InvalidSettings;
        }

        explanation = string.Empty;
        return AiCleanAiAvailability.Available;
    }

    public bool TryGetOnlineAvailability(out string explanation) =>
        GetAvailability(out explanation) == AiCleanAiAvailability.Available;

    public override string ToString() =>
        $"Enabled={Enabled}, ConsentGranted={ConsentGranted}, Provider={Provider}, Model={ModelName}";
}
