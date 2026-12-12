using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

public static partial class OnlineFileIntelligenceService
{


    public static OnlineSafetyReport GenerateBuiltInKnowledgeReport(FileForensicProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var report = new OnlineSafetyReport
        {
            FilePath = profile.FilePath,
            FileName = profile.FileName,
            ProviderUsed = "Deltempo Knowledge Base"
        };

        string ext = profile.Extension;
        string dir = profile.DirectoryPath.ToLowerInvariant();
        string age = AgePhrase(profile);
        string signature = SignaturePhrase(profile);

        // 1. Steam Games
        if (profile.DetectedEcosystem == "Steam Game Asset")
        {
            string game = profile.EcosystemItemName ?? "Steam Game";
            report.Origin = $"Steam: {game}";
            report.WhatIsIt = $"Game asset or installation package ({profile.FormattedSize}) for '{game}'.";
            report.WhatItDoes = "Stores part of the installed game's data - levels, textures, audio or patch content. Steam reads it when the game launches and when it verifies the installation.";
            report.Condition = JoinSentences($"Intact game payload still referenced by Steam's install manifest; {age}.", signature);
            report.ImpactIfDeleted = $"Steam will mark this game as corrupt or uninstalled. Launching will force Steam to re-download {profile.FormattedSize} over the internet.";
            report.Recommendation = $"Do NOT delete this single file. If you need the disk space, safely uninstall '{game}' through your Steam Library instead.";
            report.Verdict = OnlineSafetyVerdict.SafeIfUnused;
            report.SafetyScore = 40;
            report.Confidence = 90;
            return Complete(report, profile);
        }

        // 2. Epic Games
        if (profile.DetectedEcosystem == "Epic Games Store Title")
        {
            string game = profile.EcosystemItemName ?? "Epic Game";
            report.Origin = $"Epic Games Store: {game}";
            report.WhatIsIt = $"Game content package ({profile.FormattedSize}) for '{game}'.";
            report.WhatItDoes = "Holds part of the installed game's content. Epic Games Launcher reads it when the game launches and when it verifies the installation.";
            report.Condition = JoinSentences($"Installed game payload, {age}; the launcher still tracks it as part of '{game}'.", signature);
            report.ImpactIfDeleted = $"Game files will be missing and Epic Games Launcher will require file verification and a large re-download.";
            report.Recommendation = $"Keep if currently playing. Uninstall properly from the Epic Games Launcher to free disk space cleanly.";
            report.Verdict = OnlineSafetyVerdict.SafeIfUnused;
            report.SafetyScore = 40;
            report.Confidence = 90;
            return Complete(report, profile);
        }

        // 3. AI Models / Model Weights
        // '.bin' is deliberately NOT treated as model weights: it is a generic binary
        // container used by CD images, firmware, game data and models alike, so claiming
        // it is a neural network was a guess. It now reaches the generic branch instead.
        if (profile.DetectedEcosystem == "AI / Machine Learning Model Weights" ||
            ext is ".gguf" or ".safetensors" or ".ckpt" or ".onnx" or ".pt" or ".pth")
        {
            string tool = profile.EcosystemItemName ?? "AI Engine";
            report.Origin = $"AI Model Weight: {tool}";
            report.WhatIsIt = $"Neural network model weights / quantized GGUF ({profile.FormattedSize}) used for local AI inference (Ollama, LM Studio, HuggingFace, etc.).";
            report.WhatItDoes = "Holds the trained parameters of a local model. Ollama, LM Studio or HuggingFace loads this file into memory to answer prompts; deleting it removes that model from the local client.";
            report.Condition = JoinSentences($"Model weight file, {age}; only the AI client that downloaded it references it, and Windows does not.", signature);
            report.ImpactIfDeleted = $"The specific AI model will no longer be available locally. However, it can be re-pulled from HuggingFace or Ollama if needed.";
            report.Recommendation = "Safe to delete if you no longer run this specific AI model in your local LLM client.";
            report.Verdict = OnlineSafetyVerdict.SafeIfUnused;
            report.SafetyScore = 75;
            report.Confidence = 85;
            return Complete(report, profile);
        }

        // 4. Virtual Machine Disks & WSL
        if (profile.DetectedEcosystem == "Virtual Machine Disk Image" || ext is ".vmdk" or ".vhdx" or ".vdi" or ".qcow2")
        {
            string vm = profile.EcosystemItemName ?? "Virtual Machine";
            report.Origin = $"Virtualization: {vm}";
            report.WhatIsIt = $"Virtual machine hard drive disk image ({profile.FormattedSize}) containing an entire guest operating system, filesystem, and user files.";
            report.WhatItDoes = "Acts as the virtual hard drive for the guest machine. The hypervisor mounts it at startup, and every file inside the guest lives in this one container.";
            report.Condition = $"Live virtual disk, {age}. It is not a cache: it holds the only copy of the guest OS and its user data.";
            report.ImpactIfDeleted = "DESTRUCTIVE: Deleting this disk image permanently destroys the virtual machine and all data stored inside it.";
            report.Recommendation = "DO NOT DELETE unless you have deleted or backed up this virtual machine. If using WSL2, export your distro first.";
            report.Verdict = OnlineSafetyVerdict.CriticalDoNotDelete;
            report.SafetyScore = 10;
            report.Confidence = 95;
            return Complete(report, profile);
        }

        // 5. Android SDK & Emulators
        if (profile.DetectedEcosystem == "Android Developer SDK / Emulator")
        {
            report.Origin = "Android Studio / SDK Emulator";
            report.WhatIsIt = $"Android Virtual Device (AVD) image or system image snapshot ({profile.FormattedSize}) used for mobile app development.";
            report.WhatItDoes = "Provides the emulated phone's system image, user data or snapshot. Android Studio boots the virtual device from it.";
            report.Condition = $"Emulator image, {age}; Android Studio can recreate it or re-download the system image.";
            report.ImpactIfDeleted = "Android Studio emulator for this virtual phone/tablet will fail to boot or will reset to factory state.";
            report.Recommendation = "Safe to delete if you no longer test apps with this specific emulator in Android Studio.";
            report.Verdict = OnlineSafetyVerdict.SafeIfUnused;
            report.SafetyScore = 65;
            report.Confidence = 85;
            return Complete(report, profile);
        }

        // 6. Unreal / Unity Engine Caches
        if (profile.DetectedEcosystem?.Contains("Unreal") == true || profile.DetectedEcosystem?.Contains("Unity") == true)
        {
            report.Origin = profile.DetectedEcosystem;
            report.WhatIsIt = $"Compiled shader cache or derived engine asset ({profile.FormattedSize}).";
            report.WhatItDoes = "Stores shaders and derived data compiled from the project's source assets. The editor rebuilds it from those assets the next time the project opens.";
            report.Condition = $"Derived cache, {age}; regenerable, and no source asset or project file is stored here.";
            report.ImpactIfDeleted = "Zero permanent loss. The game engine editor will recompile or rebuild shaders next time the project opens (opening will take longer).";
            report.Recommendation = "Safe to delete to reclaim space if this project is closed or inactive.";
            report.Verdict = OnlineSafetyVerdict.SafeToDelete;
            report.SafetyScore = 85;
            report.Confidence = 88;
            return Complete(report, profile);
        }

        // 7. Adobe Media Cache
        if (profile.DetectedEcosystem?.Contains("Adobe") == true)
        {
            report.Origin = "Adobe Creative Cloud";
            report.WhatIsIt = $"Peak files, audio conform cache, or video scratch cache ({profile.FormattedSize}) generated by Premiere Pro / After Effects.";
            report.WhatItDoes = "Stores preview renders, audio conform files and scratch media so the editor can scrub the timeline quickly. Adobe regenerates it on demand.";
            report.Condition = $"Scratch cache, {age}; Adobe rebuilds the entries when the project is reopened.";
            report.ImpactIfDeleted = "Zero permanent data loss. Adobe will regenerate preview waveforms and conform caches next time project is opened.";
            report.Recommendation = "Looks safe to delete - scratch space that will free disk if you no longer need it.";
            report.Verdict = OnlineSafetyVerdict.SafeToDelete;
            report.SafetyScore = 95;
            report.Confidence = 92;
            return Complete(report, profile);
        }

        // 8. Downloaded ISO / Installers
        // '.bin' is not included: it is a generic binary container, not necessarily a disc
        // image. It falls through to the honest generic branch below.
        if (ext is ".iso" or ".img")
        {
            report.Origin = "Operating System / Disc Image";
            report.WhatIsIt = $"Disk image installer ({profile.FormattedSize}).";
            report.WhatItDoes = "Contains a complete installer or live environment. It is only read when mounted, burned to media, or used by a virtual machine.";
            report.Condition = $"Static disc image, {age}; Windows does not use it after installation, so it is a re-downloadable copy rather than a live component.";
            report.ImpactIfDeleted = "You will no longer have the offline setup image on disk. Re-downloading from the web will be necessary if needed.";
            report.Recommendation = "Safe to delete if you have already installed the OS or created your bootable USB flash drive.";
            report.Verdict = OnlineSafetyVerdict.SafeIfUnused;
            report.SafetyScore = 80;
            report.Confidence = 82;
            return Complete(report, profile);
        }

        // 9. Windows Core System
        if (dir.Contains(@"\windows\winsxs\") || dir.Contains(@"\windows\system32\"))
        {
            report.Origin = "Microsoft Windows Operating System";
            report.WhatIsIt = $"Critical Windows OS component or driver ({profile.FormattedSize}).";
            report.WhatItDoes = "Loaded by Windows, a driver, or the WinSxS servicing store at boot or during updates. Other system components depend on it.";
            report.Condition = JoinSentences($"Protected operating-system component, {age}; it is part of the running OS, not user data.", signature);
            report.ImpactIfDeleted = "FATAL SYSTEM FAILURE: Deleting Windows system files will cause Blue Screen of Death (BSOD) or boot failure.";
            report.Recommendation = "STRICTLY PROTECTED: Never delete system binaries directly. Use Deltempo's System Repair (DISM) tool instead.";
            report.Verdict = OnlineSafetyVerdict.CriticalDoNotDelete;
            report.SafetyScore = 0;
            report.Confidence = 95;
            return Complete(report, profile);
        }

        // 10. Executables with PE Info
        if (!string.IsNullOrWhiteSpace(profile.ProductName) || !string.IsNullOrWhiteSpace(profile.CompanyName))
        {
            string vendor = profile.CompanyName ?? "Software Vendor";
            string prod = profile.ProductName ?? profile.FileName;
            report.Origin = $"{vendor} - {prod}";
            report.WhatIsIt = $"Application executable or package ({profile.FormattedSize}). Description: {profile.FileDescription ?? "Windows Application"}.";
            report.WhatItDoes = $"Part of {prod}. It runs when the application starts, or is loaded as a library by that application.";
            report.Condition = JoinSentences($"{age.Capitalize()}.", signature);
            report.ImpactIfDeleted = "The associated application will be uninstalled or broken.";
            report.Recommendation = "Use Windows Settings > Installed Apps to uninstall properly instead of deleting file directly.";
            report.Verdict = OnlineSafetyVerdict.ReviewRequired;
            report.SafetyScore = 30;
            report.Confidence = 70;
            return Complete(report, profile);
        }

        // 11. Generic Media / Videos
        if (ext is ".mp4" or ".mkv" or ".avi" or ".mov" or ".wmv")
        {
            report.Origin = "Personal Video / Media File";
            report.WhatIsIt = $"Large video recording, movie, or media clip ({profile.FormattedSize}).";
            report.WhatItDoes = "Holds picture and audio streams that a media player decodes. No installed program depends on it.";
            report.Condition = $"{age.Capitalize()}; personal or downloaded media rather than a program component.";
            report.ImpactIfDeleted = "Permanent loss of this video file unless restored from Recycle Bin.";
            report.Recommendation = "Verify whether this is a personal video recording or movie before deleting.";
            report.Verdict = OnlineSafetyVerdict.ReviewRequired;
            report.SafetyScore = 50;
            report.Confidence = 75;
            return Complete(report, profile);
        }

        // Default Fallback
        report.Origin = !string.IsNullOrWhiteSpace(profile.DetectedMagicType) ? profile.DetectedMagicType : "Local File";
        report.WhatIsIt = $"File of type '{ext}' ({profile.FormattedSize}) located in {Path.GetFileName(profile.DirectoryPath)}.";
        report.WhatItDoes = "Read by whichever application created it. Deltempo has no specific knowledge of this format, so its role cannot be proven from the file alone.";
        report.Condition = $"{age.Capitalize()}; the file signature is {(string.IsNullOrWhiteSpace(profile.DetectedMagicType) ? "unrecognised" : profile.DetectedMagicType)} and its owner is unknown.";
        report.ImpactIfDeleted = "Depends on whether the parent application actively relies on this file.";
        report.Recommendation = "Review the folder location in File Explorer before removing.";
        report.Verdict = OnlineSafetyVerdict.ReviewRequired;
        report.SafetyScore = 50;
        report.Confidence = 40;
        return Complete(report, profile);
    }

    /// <summary>
    /// Fills the report fields every branch must carry, so no code path can return a
    /// half-explained verdict. Built-in answers are authoritative for the built-in
    /// engine and are marked verified; provider fallbacks clear the flag afterwards.
    /// </summary>
    private static OnlineSafetyReport Complete(OnlineSafetyReport report, FileForensicProfile profile)
    {
        if (report.Evidence.Count == 0)
        {
            report.Evidence = BuildEvidence(profile);
        }

        if (string.IsNullOrWhiteSpace(report.WhatItDoes))
        {
            report.WhatItDoes = "No documented runtime role for this format; treat it as data belonging to its parent application.";
        }

        if (string.IsNullOrWhiteSpace(report.Condition))
        {
            report.Condition = $"{AgePhrase(profile).Capitalize()}; ownership and runtime role are not established from the file alone.";
        }

        report.Confidence = Math.Clamp(report.Confidence, 1, 100);
        report.IsVerified = true;
        return report;
    }

    /// <summary>
    /// Builds the factual evidence list shown in the UI and sent to a provider. It is
    /// derived only from what the forensic pass actually observed.
    /// </summary>
    private static List<string> BuildEvidence(FileForensicProfile profile)
    {
        var evidence = new List<string>();

        if (!string.IsNullOrWhiteSpace(profile.DetectedMagicType))
        {
            evidence.Add($"File signature: {profile.DetectedMagicType}");
        }
        else if (!string.IsNullOrWhiteSpace(profile.Extension))
        {
            evidence.Add($"Extension: {profile.Extension} (no recognised file signature)");
        }

        if (!string.IsNullOrWhiteSpace(profile.DetectedEcosystem))
        {
            string ecosystem = string.IsNullOrWhiteSpace(profile.EcosystemItemName)
                ? profile.DetectedEcosystem
                : $"{profile.DetectedEcosystem} ({profile.EcosystemItemName})";
            evidence.Add($"Software ecosystem: {ecosystem}");
        }

        if (!string.IsNullOrWhiteSpace(profile.DigitalSigner))
        {
            evidence.Add($"Authenticode signature: {profile.DigitalSigner}");
        }
        else if (profile.Extension is ".exe" or ".dll" or ".sys" or ".msi")
        {
            evidence.Add("Authenticode signature: not signed");
        }

        if (!string.IsNullOrWhiteSpace(profile.ProductName))
        {
            string product = string.IsNullOrWhiteSpace(profile.CompanyName)
                ? profile.ProductName
                : $"{profile.ProductName} ({profile.CompanyName})";
            evidence.Add($"Product metadata: {product}");
        }

        if (profile.SizeBytes > 0)
        {
            evidence.Add($"Size on disk: {profile.FormattedSize}");
        }

        if (profile.LastModified != default)
        {
            evidence.Add($"Last modified: {profile.LastModified:yyyy-MM-dd} ({AgePhrase(profile)})");
        }

        if (!string.IsNullOrWhiteSpace(profile.GeneralizedLocation))
        {
            evidence.Add($"Location: {profile.GeneralizedLocation}");
        }

        return evidence;
    }

    /// <summary>Plain-English age, used in both the evidence list and the condition line.</summary>
    private static string AgePhrase(FileForensicProfile profile)
    {
        if (profile.LastModified == default) return "modification time unavailable";

        TimeSpan age = DateTime.UtcNow - profile.LastModified;
        if (age < TimeSpan.Zero) return "modification time is in the future";
        if (age.TotalHours < 1) return "modified within the last hour";
        if (age.TotalDays < 1) return "modified today";
        if (age.TotalDays < 30) return $"modified {(int)age.TotalDays} days ago";
        if (age.TotalDays < 365) return $"modified about {Math.Max(1, (int)(age.TotalDays / 30))} months ago";
        return $"modified over {(int)(age.TotalDays / 365)} year(s) ago";
    }

    /// <summary>Signature sentence for the condition line; empty when not applicable.</summary>
    private static string SignaturePhrase(FileForensicProfile profile)
    {
        if (!string.IsNullOrWhiteSpace(profile.DigitalSigner))
        {
            return $"Digitally signed by {profile.DigitalSigner}.";
        }

        return profile.Extension is ".exe" or ".dll" or ".sys" or ".msi"
            ? "The binary carries no Authenticode signature."
            : string.Empty;
    }

    private static string JoinSentences(params string?[] sentences)
        => string.Join(" ", sentences.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>Uppercases the first character so a fragment can start a sentence.</summary>
    private static string Capitalize(this string value)
        => string.IsNullOrEmpty(value) ? value : char.ToUpperInvariant(value[0]) + value[1..];

}
