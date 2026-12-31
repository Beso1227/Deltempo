using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinTempCleaner.Core.AiClean;

/// <summary>
/// Persists sanitized AI Clean reports as JSON. Reports contain aggregate outcomes and
/// volume facts only; no file paths or file names are written.
/// </summary>
public sealed class AiCleanReportStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public AiCleanReportStore()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo",
            "ai-clean-reports"))
    {
    }

    public AiCleanReportStore(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            throw new ArgumentException("A report directory is required.", nameof(directoryPath));
        }

        DirectoryPath = directoryPath;
    }

    public string DirectoryPath { get; }

    public AiCleanReportSaveResult Save(AiCleanReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        string? tempPath = null;
        try
        {
            Directory.CreateDirectory(DirectoryPath);

            string stamp = (report.CompletedUtc == default ? DateTime.UtcNow : report.CompletedUtc)
                .ToString("yyyyMMdd-HHmmss");
            string id = new(report.ReportId.Where(char.IsLetterOrDigit).Take(12).ToArray());
            if (string.IsNullOrEmpty(id))
            {
                id = Guid.NewGuid().ToString("N")[..12];
            }

            string path = Path.Combine(DirectoryPath, $"ai-clean-{stamp}-{id}.json");
            tempPath = path + ".tmp-" + Guid.NewGuid().ToString("N")[..8];

            string json = JsonSerializer.Serialize(report, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite: true);
            tempPath = null;

            report.PersistedPath = path;
            report.PersistenceError = null;
            return new AiCleanReportSaveResult(true, path, null);
        }
        catch (Exception ex)
        {
            report.PersistedPath = null;
            report.PersistenceError = ex.Message;
            return new AiCleanReportSaveResult(false, string.Empty, ex.Message);
        }
        finally
        {
            if (tempPath != null)
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                    // Best-effort cleanup; the save failure is already reported.
                }
            }
        }
    }
}
