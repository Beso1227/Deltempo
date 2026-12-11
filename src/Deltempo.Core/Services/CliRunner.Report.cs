using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

/// <summary>
/// `deltempo report` — the one-call PC health dossier. JSON mode
/// writes JSON and nothing else to stdout (banner/animation are
/// already disabled for --json by CliPresentation.ShouldAnimate);
/// text mode renders the same measured facts for a human.
/// </summary>
public static partial class CliRunner
{
    private static async Task<int> HandleHealthReportAsync(string[] args)
    {
        bool isJson = HasFlag(args, "--json", "-j");
        bool deep = HasFlag(args, "--deep");
        string? rootArg = GetOptionValue(args, "--root", "--path");
        string? positional = args.Length > 1 && !args[1].StartsWith("-", StringComparison.Ordinal)
            ? args[1].Trim('"', '\'')
            : null;

        var options = new HealthReportService.Options
        {
            Deep = deep,
            RootPath = rootArg ?? positional,
        };

        object report;
        try
        {
            report = await HealthReportService.BuildAsync(options).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = ex.Message, errorCode = "REPORT-FAILED" }));
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"  [X] Health report failed: {ex.Message}");
                Console.ResetColor();
            }

            return 1;
        }

        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("  [Deltempo] PC Health Report");
        Console.ResetColor();

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("drive", out var drive) && drive.ValueKind == JsonValueKind.Object)
        {
            if (drive.TryGetProperty("unavailable", out var driveUnavailable))
            {
                Console.WriteLine($"  Drive: unavailable ({driveUnavailable.GetString()})");
            }
            else
            {
                Console.WriteLine(
                    $"  Drive {drive.GetProperty("driveLetter").GetString()}: {FormatReportBytes(drive.GetProperty("freeBytes").GetInt64())} free of {FormatReportBytes(drive.GetProperty("totalBytes").GetInt64())} ({drive.GetProperty("freePercent").GetDouble():F1}% free)");
            }
        }

        if (root.TryGetProperty("memory", out var memory) && memory.ValueKind == JsonValueKind.Object)
        {
            if (memory.TryGetProperty("unavailable", out var memUnavailable))
            {
                Console.WriteLine($"  Memory: unavailable ({memUnavailable.GetString()})");
            }
            else
            {
                Console.WriteLine(
                    $"  Memory: {FormatReportBytes(memory.GetProperty("usedBytes").GetInt64())} used of {FormatReportBytes(memory.GetProperty("totalBytes").GetInt64())} ({memory.GetProperty("usedPercent").GetDouble():F0}%)");
            }
        }

        if (root.TryGetProperty("history", out var history) && history.ValueKind == JsonValueKind.Object)
        {
            int snapshots = history.GetProperty("snapshotCount").GetInt32();
            Console.WriteLine($"  Scan snapshots: {snapshots}");
            var forecast = history.GetProperty("forecast");
            if (forecast.ValueKind == JsonValueKind.Object && forecast.TryGetProperty("bytesPerDay", out var perDay))
            {
                Console.WriteLine($"  Growth: +{FormatReportBytes((long)perDay.GetDouble())}/day (projected full: {forecast.GetProperty("projectedExhaustionUtc").GetString()})");
            }
            else if (forecast.ValueKind == JsonValueKind.Object && forecast.TryGetProperty("unavailable", out var reason))
            {
                Console.WriteLine($"  Forecast: unavailable ({reason.GetString()})");
            }
        }

        if (deep)
        {
            Console.WriteLine("  Tip: re-run with --json for the full machine-readable dossier.");
        }
        else
        {
            Console.WriteLine("  Tip: add --deep for duplicate + Steam shader-cache totals, --json for agents.");
        }

        return 0;
    }

    private static string FormatReportBytes(long bytes) => TargetFolderInfo.FormatBytes(bytes);
}
