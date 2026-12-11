using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using WinTempCleaner.Core.Diagnostics;

namespace WinTempCleaner.Services;

/// <summary>
/// `deltempo diagnostics` — inspect local crash incidents from the
/// terminal. `list` shows incident IDs, `show <id>` prints one
/// bundle's summary/error/log, `open` reveals the folder. JSON
/// mode (list/show) emits structured data only on stdout.
/// </summary>
public static partial class CliRunner
{
    private static int HandleDiagnostics(string[] args)
    {
        bool isJson = HasFlag(args, "--json", "-j");
        string sub = args.Length > 1 && !args[1].StartsWith("-", StringComparison.Ordinal)
            ? args[1].ToLowerInvariant()
            : "list";

        try
        {
            return sub switch
            {
                "show" => ShowIncident(args, isJson),
                "open" => OpenDiagnosticsFolder(isJson),
                "list" => ListIncidents(isJson),
                _ => UnknownDiagnosticsVerb(sub, isJson),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = ex.Message, errorCode = "DIAGNOSTICS-FAILED" }));
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"  [X] Diagnostics failed: {ex.Message}");
                Console.ResetColor();
            }

            return 1;
        }
    }

    private static int ListIncidents(bool isJson)
    {
        var ids = DiagnosticIncidentService.ListIncidentIds();
        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                incidentsDirectory = DiagnosticIncidentService.GetDefaultIncidentsDirectory(),
                count = ids.Count,
                incidents = ids,
            }));
            return 0;
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("  [Deltempo] Crash incidents (newest first):");
        Console.ResetColor();
        if (ids.Count == 0)
        {
            Console.WriteLine("    None captured yet. Incidents appear here after a crash or failure.");
            Console.WriteLine($"    Folder: {DiagnosticIncidentService.GetDefaultIncidentsDirectory()}");
            return 0;
        }

        foreach (string id in ids)
        {
            Console.WriteLine($"    {id}");
        }

        Console.WriteLine("  Run `deltempo diagnostics show <id>` for details.");
        return 0;
    }

    private static int ShowIncident(string[] args, bool isJson)
    {
        string? id = args.Length > 2 && !args[2].StartsWith("-", StringComparison.Ordinal)
            ? args[2]
            : GetOptionValue(args, "--id");
        if (string.IsNullOrWhiteSpace(id))
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = "missing incident id", errorCode = "BAD-ARGUMENT" }));
            }
            else
            {
                Console.WriteLine("  Usage: deltempo diagnostics show <incident-id>");
            }

            return 1;
        }

        string root = DiagnosticIncidentService.GetDefaultIncidentsDirectory();
        string dir = Path.Combine(root, Path.GetFileName(id));
        if (!Directory.Exists(dir))
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = "incident not found", incidentId = id, errorCode = "NOT-FOUND" }));
            }
            else
            {
                Console.WriteLine($"  Incident not found: {id}");
            }

            return 1;
        }

        string ManifestText(string name)
        {
            string path = Path.Combine(dir, name);
            return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        }

        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                incidentId = id,
                directory = dir,
                summary = ManifestText("summary.txt"),
                error = ManifestText("error.txt"),
                log = ManifestText("app.log"),
            }));
            return 0;
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"  [Deltempo] Incident {id}");
        Console.ResetColor();
        Console.WriteLine(ManifestText("summary.txt"));
        string error = ManifestText("error.txt");
        if (!string.IsNullOrWhiteSpace(error))
        {
            Console.WriteLine(error);
        }
        return 0;
    }

    private static int OpenDiagnosticsFolder(bool isJson)
    {
        string dir = DiagnosticIncidentService.GetDefaultIncidentsDirectory();
        Directory.CreateDirectory(dir);
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = ex.Message, errorCode = "OPEN-FAILED", directory = dir }));
            }
            else
            {
                Console.WriteLine($"  Could not open Explorer: {ex.Message}");
                Console.WriteLine($"  Folder: {dir}");
            }

            return 1;
        }

        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { opened = dir }));
        }
        else
        {
            Console.WriteLine($"  Opened: {dir}");
        }

        return 0;
    }

    private static int UnknownDiagnosticsVerb(string sub, bool isJson)
    {
        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { error = $"unknown diagnostics verb: {sub}", errorCode = "BAD-ARGUMENT" }));
        }
        else
        {
            Console.WriteLine($"  Unknown diagnostics verb '{sub}'. Use: list | show <id> | open");
        }

        return 1;
    }
}
