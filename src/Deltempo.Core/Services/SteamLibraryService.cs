using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WinTempCleaner.Services;

/// <summary>One installed Steam game with its measured footprint split.</summary>
public sealed class SteamGameInfo
{
    public string AppId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string LibraryPath { get; set; } = string.Empty;

    /// <summary>Full path of the game install (steamapps/common/&lt;installdir&gt;).</summary>
    public string InstallPath { get; set; } = string.Empty;

    /// <summary>SizeOnDisk reported by Steam's own manifest, when present.</summary>
    public long? ReportedSizeBytes { get; set; }

    /// <summary>Measured install size, or null when the folder could not be read.</summary>
    public long? MeasuredInstallBytes { get; set; }

    /// <summary>Shader cache folder — the only part that regenerates and may be offered for removal.</summary>
    public string ShaderCachePath { get; set; } = string.Empty;

    public long? ShaderCacheBytes { get; set; }

    /// <summary>Workshop content owned by this game (never offered: it is subscribed content).</summary>
    public long? WorkshopBytes { get; set; }
}

/// <summary>Result of a Steam library discovery.</summary>
public sealed class SteamLibraryScanResult
{
    public string? SteamRoot { get; set; }
    public List<string> LibraryPaths { get; set; } = new();
    public List<SteamGameInfo> Games { get; set; } = new();
    public List<string> Notes { get; set; } = new();
}

/// <summary>
/// Reads Steam's own library manifests (libraryfolders.vdf +
/// appmanifest_*.acf) and measures each game with the same folder
/// walk as the folder scan. Every split is reported, but only the shader
/// cache is ever presented as removable — the base install costs a
/// re-download and workshop content is a subscription, so neither
/// gets a delete path here.
/// </summary>
public static class SteamLibraryService
{
    public static string? LocateSteamRoot()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is string fromRegistry && Directory.Exists(fromRegistry))
            {
                return fromRegistry;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Fall through to well-known install locations.
        }

        foreach (string candidate in WellKnownCandidates())
        {
            if (Directory.Exists(Path.Combine(candidate, "steamapps")))
            {
                return candidate;
            }
        }

        return null;
    }

    private static IEnumerable<string> WellKnownCandidates()
    {
        string? pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(pf86))
        {
            yield return Path.Combine(pf86, "Steam");
        }

        string? pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(pf))
        {
            yield return Path.Combine(pf, "Steam");
        }
    }

    public static async Task<SteamLibraryScanResult> ScanSteamAsync(
        string? steamRootOverride = null,
        bool measure = true,
        CancellationToken cancellationToken = default)
    {
        var result = new SteamLibraryScanResult();
        string? root = steamRootOverride ?? LocateSteamRoot();
        if (root == null || !Directory.Exists(root))
        {
            result.Notes.Add("Steam was not found on this machine.");
            return result;
        }

        result.SteamRoot = root;
        var libraries = DiscoverLibraries(root, result.Notes);
        result.LibraryPaths = libraries;

        foreach (string library in libraries)
        {
            foreach (var game in DiscoverGames(library, result.Notes))
            {
                result.Games.Add(game);
            }
        }

        if (measure)
        {
            foreach (var game in result.Games)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await MeasureGameAsync(game, cancellationToken).ConfigureAwait(false);
            }
        }

        result.Games.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    private static async Task MeasureGameAsync(SteamGameInfo game, CancellationToken cancellationToken)
    {
        game.MeasuredInstallBytes = await MeasureFolderBytesAsync(game.InstallPath, cancellationToken)
            .ConfigureAwait(false);
        game.ShaderCacheBytes = await MeasureFolderBytesAsync(game.ShaderCachePath, cancellationToken)
            .ConfigureAwait(false);

        string workshopRoot = Path.Combine(game.LibraryPath, "steamapps", "workshop", "content", game.AppId);
        game.WorkshopBytes = await MeasureFolderBytesAsync(workshopRoot, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<long?> MeasureFolderBytesAsync(string path, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(path))
        {
            return null;
        }

        try
        {
            var snapshot = await FolderScanHistoryService.ScanFolderAsync(path, cancellationToken)
                .ConfigureAwait(false);
            return snapshot.TotalBytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (ex is OperationCanceledException)
            {
                throw;
            }

            return null;
        }
    }

    private static List<string> DiscoverLibraries(string steamRoot, List<string> notes)
    {
        var libraries = new List<string> { steamRoot };
        string vdfPath = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdfPath))
        {
            notes.Add("libraryfolders.vdf not found; only the main Steam library was read.");
            return libraries;
        }

        try
        {
            var parsed = ParseKeyValuesFile(vdfPath);
            if (TryGetChild(parsed, "libraryfolders", out var folders) && folders is Dictionary<string, object?> folderMap)
            {
                foreach (object? child in folderMap.Values)
                {
                    if (child is Dictionary<string, object?> entry &&
                        TryGetChild(entry, "path", out var pathValue) &&
                        pathValue is string path &&
                        Directory.Exists(path) &&
                        !libraries.Any(l => SamePath(l, path)))
                    {
                        libraries.Add(path);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            notes.Add($"libraryfolders.vdf could not be parsed ({ex.Message}); only the main library was read.");
        }

        return libraries;
    }

    private static List<SteamGameInfo> DiscoverGames(string libraryPath, List<string> notes)
    {
        var games = new List<SteamGameInfo>();
        string appsDir = Path.Combine(libraryPath, "steamapps");
        if (!Directory.Exists(appsDir))
        {
            return games;
        }

        foreach (string manifest in Directory.EnumerateFiles(appsDir, "appmanifest_*.acf"))
        {
            try
            {
                var parsed = ParseKeyValuesFile(manifest);
                if (!TryGetChild(parsed, "AppState", out var state) || state is not Dictionary<string, object?> app)
                {
                    continue;
                }

                string appId = GetString(app, "appid");
                string installDir = GetString(app, "installdir");
                if (appId.Length == 0 || installDir.Length == 0)
                {
                    continue;
                }

                long? reported = long.TryParse(GetString(app, "SizeOnDisk"), out long size) ? size : null;
                games.Add(new SteamGameInfo
                {
                    AppId = appId,
                    Name = GetString(app, "name"),
                    LibraryPath = libraryPath,
                    InstallPath = Path.Combine(libraryPath, "steamapps", "common", installDir),
                    ReportedSizeBytes = reported,
                    ShaderCachePath = Path.Combine(libraryPath, "steamapps", "shadercache", appId),
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                notes.Add($"A game manifest could not be parsed ({Path.GetFileName(manifest)}).");
            }
        }

        return games;
    }

    private static bool SamePath(string a, string b)
    {
        return string.Equals(
            Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);
    }

    internal static Dictionary<string, object?> ParseKeyValuesFile(string path)
    {
        string text = File.ReadAllText(path);
        var tokens = TokenizeKeyValues(text);
        int index = 0;
        return ParseKeyValueBlock(tokens, ref index, nested: false);
    }

    private static Dictionary<string, object?> ParseKeyValueBlock(
        List<string> tokens,
        ref int index,
        bool nested)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        while (index < tokens.Count)
        {
            string token = tokens[index];
            if (token == "}")
            {
                index++;
                if (nested)
                {
                    return result;
                }

                continue;
            }

            if (token == "{")
            {
                throw new InvalidDataException("Unexpected '{' in KeyValues data.");
            }

            string key = token;
            index++;
            if (index >= tokens.Count)
            {
                result[key] = string.Empty;
                break;
            }

            if (tokens[index] == "{")
            {
                index++;
                result[key] = ParseKeyValueBlock(tokens, ref index, nested: true);
            }
            else
            {
                result[key] = tokens[index++];
            }
        }

        return result;
    }

    private static List<string> TokenizeKeyValues(string text)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        bool inToken = false;

        void Flush()
        {
            if (inToken)
            {
                tokens.Add(current.ToString());
                current.Clear();
                inToken = false;
            }
        }

        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                Flush();
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }

                continue;
            }

            if (c == '"')
            {
                Flush();
                i++;
                var quoted = new StringBuilder();
                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] == '"')
                    {
                        quoted.Append('"');
                        i += 2;
                        continue;
                    }

                    quoted.Append(text[i]);
                    i++;
                }

                i++;
                tokens.Add(quoted.ToString());
                continue;
            }

            if (c == '{' || c == '}')
            {
                Flush();
                tokens.Add(c.ToString());
                i++;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                Flush();
                i++;
                continue;
            }

            current.Append(c);
            inToken = true;
            i++;
        }

        Flush();
        return tokens;
    }

    private static bool TryGetChild(
        Dictionary<string, object?> map,
        string key,
        out object? value)
    {
        return map.TryGetValue(key, out value);
    }

    private static string GetString(Dictionary<string, object?> map, string key)
    {
        return map.TryGetValue(key, out var value) && value is string text ? text : string.Empty;
    }
}
