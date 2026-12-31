using System.Text;
using WinTempCleaner.Services;

namespace WinTempCleaner.Core.AiClean;

/// <summary>
/// Builds the two small, read-only AI prompts used by AI Clean. The model is told to
/// narrate/rank only and never to emit numbers, paths, file names, or deletion commands.
/// </summary>
public static class AiCleanPromptBuilder
{
    public const string NarrationSystemPrompt =
        "You are a conservative disk-cleanup planning assistant inside Deltempo. " +
        "You only explain and prioritize measured cleanup scopes. You never choose files, " +
        "never create paths, and never issue deletion commands. Reply with exactly one valid " +
        "JSON object and no markdown. The only allowed keys are headline, narration, and " +
        "priorities. priorities is an array of objects with only scopeId, rank, and reason. " +
        "Every scopeId must be copied exactly from the provided digest; never invent a scope. " +
        "Do not include any digits, sizes, percentages, file paths, or file names anywhere. " +
        "Keep headline and each reason under 160 characters and narration under 320 characters.";

    public const string GreetingSystemPrompt =
        "You are the friendly welcome voice of Deltempo AI Clean. Reply with exactly one " +
        "valid JSON object and no markdown. The only allowed key is greeting. The greeting " +
        "must be one short, calm sentence under 160 characters. Do not include digits, sizes, " +
        "percentages, file paths, file names, or promises about what will be deleted.";

    public static AiChatRequest BuildNarrationRequest(AiCleanAiSettings settings, AiCleanDigest digest)
    {
        System.ArgumentNullException.ThrowIfNull(settings);
        System.ArgumentNullException.ThrowIfNull(digest);

        string provider = string.IsNullOrWhiteSpace(settings.Provider) ? "BuiltIn" : settings.Provider.Trim();
        string model = AiModelCatalog.ResolveModelId(provider, settings.ModelName);
        string digestJson = AiCleanDigestBuilder.SerializeForPrompt(digest);

        var prompt = new StringBuilder();
        prompt.AppendLine("Rank the measured cleanup scopes below by practical value, using only the supplied scope ids.");
        prompt.AppendLine("Return JSON shaped as:");
        prompt.AppendLine("{\"headline\":\"...\",\"narration\":\"...\",\"priorities\":[{\"scopeId\":\"...\",\"rank\":1,\"reason\":\"...\"}]}");
        prompt.AppendLine("Only rank scopes with eligible work if any exist. Reasons must be qualitative and contain no digits.");
        prompt.AppendLine("Measured digest:");
        prompt.AppendLine(digestJson);
        prompt.AppendLine(BuildLanguageInstruction());

        return new AiChatRequest(
            Provider: provider,
            ApiKey: string.IsNullOrWhiteSpace(settings.ApiKey) ? null : settings.ApiKey,
            ModelId: model,
            SystemPrompt: NarrationSystemPrompt,
            UserPrompt: prompt.ToString(),
            OllamaEndpoint: string.IsNullOrWhiteSpace(settings.OllamaEndpoint) ? null : settings.OllamaEndpoint,
            Temperature: 0.1);
    }

    public static AiChatRequest BuildGreetingRequest(AiCleanAiSettings settings, AiCleanGreetingContext context)
    {
        System.ArgumentNullException.ThrowIfNull(settings);
        System.ArgumentNullException.ThrowIfNull(context);

        string provider = string.IsNullOrWhiteSpace(settings.Provider) ? "BuiltIn" : settings.Provider.Trim();
        string model = AiModelCatalog.ResolveModelId(provider, settings.ModelName);
        string drive = context.HasDrive && !string.IsNullOrWhiteSpace(context.DriveDisplayName)
            ? "A drive has been detected, but do not name its capacity or paths."
            : "No drive has been selected yet.";

        return new AiChatRequest(
            Provider: provider,
            ApiKey: string.IsNullOrWhiteSpace(settings.ApiKey) ? null : settings.ApiKey,
            ModelId: model,
            SystemPrompt: GreetingSystemPrompt,
            UserPrompt: $"Write a short welcome greeting for a guided, read-only-first cleanup assistant. {drive} " +
                        "Return only {\"greeting\":\"...\"}. " + BuildLanguageInstruction(),
            OllamaEndpoint: string.IsNullOrWhiteSpace(settings.OllamaEndpoint) ? null : settings.OllamaEndpoint,
            Temperature: 0.2);
    }

    /// <summary>
    /// Concise language directive for the model based only on the app's current UI language.
    /// No user, drive, or file data is added here; digest privacy stays unchanged.
    /// </summary>
    internal static string BuildLanguageInstruction()
    {
        string code = LocalizationService.CurrentLanguage;
        string languageName = code switch
        {
            "ar" => "Arabic",
            "es" => "Spanish",
            "fr" => "French",
            "de" => "German",
            _ => "English"
        };
        return $"Write all user-facing text in {languageName} ({code}).";
    }
}
