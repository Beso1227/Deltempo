using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Core.Services;

namespace WinTempCleaner.Services;

/// <summary>
/// Minimal MCP (Model Context Protocol) server over stdio:
/// newline-delimited JSON-RPC 2.0 on stdin/stdout, diagnostics to
/// stderr only. Built into the existing CLI binary — no listener,
/// no network, no extra package. Tool surface mirrors the plan:
/// read-only inspection plus plan creation, with execution only
/// through the plan/confirm protocol in <see cref="AgentPlanService"/>.
/// </summary>
public static class McpServerService
{
    public const string ProtocolVersion = "2025-03-26";
    public const string ServerName = "deltempo";
    public const string ServerVersion = "4.1.0";

    /// <summary>
    /// The one-click connection prompt copied by the Settings →
    /// AI Agents (MCP) page. The user pastes this into any coding
    /// agent; the agent finds the CLI path, writes its own MCP
    /// config, reconnects, and proves the link with a health report.
    /// </summary>
    public static string BuildConnectionPrompt(string cliPath)
    {
        string safePath = string.IsNullOrWhiteSpace(cliPath)
            ? "<deltempo_cli.exe path>"
            : cliPath.Trim().Trim('"');
        return
            "Connect Deltempo to yourself via MCP:\n" +
            "1) Run `deltempo register --status` to find the CLI path.\n" +
            $"2) Add an MCP server named \"deltempo\" running \"{safePath}\" with args [\"mcp\"] to your MCP config.\n" +
            "3) Restart/reload so the tools load, then call get_health_report and show me a short summary.";
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null,
    };

    public sealed record ToolDefinition(
        string Name,
        string Description,
        string InputSchemaJson,
        Func<JsonElement, CancellationToken, Task<object>> Handler);

    public static IReadOnlyList<ToolDefinition> Tools { get; } = BuildTools();

    public static async Task<int> RunAsync(
        TextReader input,
        TextWriter output,
        TextWriter diagnostics,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(diagnostics);

        var lineReader = new CappedLineReader(input);
        string? line;
        while ((line = await lineReader.ReadLineAsync(MaxLineChars, cancellationToken).ConfigureAwait(false)) != null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            string? response = await HandleLineAsync(line, diagnostics, cancellationToken).ConfigureAwait(false);
            if (response != null)
            {
                await output.WriteLineAsync(response, cancellationToken).ConfigureAwait(false);
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return 0;
    }

    /// <summary>Per-line input cap (1 MiB). Requests are small JSON objects; an unbounded line is a memory-exhaustion vector for whoever fronts this server.</summary>
    private const int MaxLineChars = 1024 * 1024;

    /// <summary>
    /// Stateful capped line reader. Chunk reads must preserve the leftover past each
    /// newline (a naive read-chunk-until-newline loop discards the next line's start).
    /// An oversize line is drained to its terminator and reported as a JSON string
    /// sentinel, which the dispatcher rejects as a non-object request - the loop
    /// keeps serving instead of buffering forever.
    /// </summary>
    private sealed class CappedLineReader
    {
        private const string OversizeSentinel = "\"__oversize_line__\"";

        private readonly TextReader _input;
        private readonly char[] _buffer = new char[4096];
        private int _pos;
        private int _len;

        public CappedLineReader(TextReader input) => _input = input;

        public async Task<string?> ReadLineAsync(int maxChars, CancellationToken cancellationToken)
        {
            var sb = new StringBuilder();
            bool overflowing = false;

            while (true)
            {
                if (_pos >= _len)
                {
                    _len = await _input.ReadAsync(_buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                    _pos = 0;
                    if (_len == 0)
                    {
                        if (sb.Length == 0 && !overflowing)
                        {
                            return null;
                        }

                        return overflowing ? OversizeSentinel : sb.ToString().TrimEnd('\r');
                    }
                }

                char c = _buffer[_pos++];
                if (c == '\n')
                {
                    return overflowing ? OversizeSentinel : sb.ToString().TrimEnd('\r');
                }

                if (overflowing)
                {
                    continue;
                }

                if (sb.Length < maxChars)
                {
                    sb.Append(c);
                }
                else
                {
                    overflowing = true;
                    sb.Clear();
                }
            }
        }
    }

    internal static async Task<string?> HandleLineAsync(
        string line,
        TextWriter diagnostics,
        CancellationToken cancellationToken)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException ex)
        {
            await diagnostics.WriteLineAsync($"[deltempo-mcp] unparseable line: {ex.Message}", cancellationToken).ConfigureAwait(false);
            return Error(null, -32700, "Parse error");
        }

        using (document)
        {
            var root = document.RootElement;

            // Valid JSON but not an object (`[]`, `"x"`, `123`): TryGetProperty below
            // would throw InvalidOperationException OUTSIDE the dispatch guard and
            // terminate the whole server loop. Answer Invalid Request and keep serving.
            if (root.ValueKind != JsonValueKind.Object)
            {
                await diagnostics.WriteLineAsync("[deltempo-mcp] non-object request line", cancellationToken).ConfigureAwait(false);
                return Error(null, -32600, "Invalid Request");
            }

            string? id = root.TryGetProperty("id", out var idElement) ? idElement.GetRawText() : null;
            string method = root.TryGetProperty("method", out var methodElement) && methodElement.ValueKind == JsonValueKind.String
                ? methodElement.GetString() ?? string.Empty
                : string.Empty;

            try
            {
                return method switch
                {
                    "initialize" => Success(id, new
                    {
                        protocolVersion = ProtocolVersion,
                        capabilities = new { tools = new { listChanged = false } },
                        serverInfo = new { name = ServerName, version = ServerVersion },
                    }),
                    "notifications/initialized" => null,
                    "notifications/cancelled" => null,
                    "ping" => Success(id, new { }),
                    "tools/list" => Success(id, new
                    {
                        tools = Tools.Select(t => new
                        {
                            name = t.Name,
                            description = t.Description,
                            inputSchema = JsonDocument.Parse(t.InputSchemaJson).RootElement.Clone(),
                        }).ToList(),
                    }),
                    "tools/call" => await HandleToolCallAsync(root, id, cancellationToken).ConfigureAwait(false),
                    _ => id == null
                        ? null
                        : Error(id, -32601, $"Method not found: {method}"),
                };
            }
            catch (OperationCanceledException)
            {
                return id == null ? null : Error(id, -32800, "Request cancelled");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                await diagnostics.WriteLineAsync($"[deltempo-mcp] {method} failed: {ex.Message}", cancellationToken).ConfigureAwait(false);
                return id == null ? null : Error(id, -32603, ex.Message);
            }
        }
    }

    private static async Task<string?> HandleToolCallAsync(JsonElement root, string? id, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("params", out var parameters) || parameters.ValueKind != JsonValueKind.Object)
        {
            return Error(id, -32602, "Missing params object");
        }

        string toolName = parameters.TryGetProperty("name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String
            ? nameElement.GetString() ?? string.Empty
            : string.Empty;
        var tool = Tools.FirstOrDefault(t => string.Equals(t.Name, toolName, StringComparison.Ordinal));
        if (tool == null)
        {
            return Error(id, -32602, $"Unknown tool: {toolName}");
        }

        JsonElement arguments = parameters.TryGetProperty("arguments", out var argsElement) && argsElement.ValueKind == JsonValueKind.Object
            ? argsElement
            : JsonDocument.Parse("{}").RootElement.Clone();

        try
        {
            object result = await tool.Handler(arguments, cancellationToken).ConfigureAwait(false);
            string resultJson = JsonSerializer.Serialize(result, JsonOptions);
            return Success(id, new
            {
                content = new[]
                {
                    new { type = "text", text = resultJson },
                },
                structuredContent = JsonDocument.Parse(resultJson).RootElement.Clone(),
                isError = false,
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or OperationCanceledException)
        {
            if (ex is OperationCanceledException)
            {
                throw;
            }

            return Success(id, new
            {
                content = new[]
                {
                    new { type = "text", text = JsonSerializer.Serialize(new { error = ex.Message, errorCode = "TOOL-FAILED" }) },
                },
                isError = true,
            });
        }
    }

    private static string Success(string? id, object result)
    {
        var payload = new System.Text.Json.Nodes.JsonObject
        {
            ["jsonrpc"] = "2.0",
        };
        if (id != null)
        {
            payload["id"] = System.Text.Json.Nodes.JsonNode.Parse(id);
        }

        payload["result"] = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(result, JsonOptions));
        return payload.ToJsonString(JsonOptions);
    }

    private static string Error(string? id, int code, string message)
    {
        var payload = new System.Text.Json.Nodes.JsonObject
        {
            ["jsonrpc"] = "2.0",
        };
        if (id != null)
        {
            payload["id"] = System.Text.Json.Nodes.JsonNode.Parse(id);
        }

        payload["error"] = new System.Text.Json.Nodes.JsonObject
        {
            ["code"] = code,
            ["message"] = message,
        };
        return payload.ToJsonString(JsonOptions);
    }

    private static IReadOnlyList<ToolDefinition> BuildTools()
    {
        return new List<ToolDefinition>
        {
            new("get_health_report",
                "Measured PC health dossier (drive, memory, volume accounting, forecasts, budgets). Set deep=true for duplicate + Steam totals.",
                """{"type":"object","properties":{"deep":{"type":"boolean","default":false},"rootPath":{"type":"string"}},"required":[]}""",
                async (args, ct) =>
                {
                    var options = new HealthReportService.Options
                    {
                        Deep = GetBool(args, "deep"),
                        RootPath = GetString(args, "rootPath"),
                    };
                    return await HealthReportService.BuildAsync(options, ct).ConfigureAwait(false);
                }),
            new("get_recent_errors",
                "Recent local crash incidents (newest first). Metadata only; use diagnostics bundle for detail.",
                """{"type":"object","properties":{"limit":{"type":"integer","default":10}},"required":[]}""",
                (args, _) =>
                {
                    int limit = Math.Clamp(GetInt(args, "limit", 10), 1, 50);
                    var ids = DiagnosticIncidentService.ListIncidentIds().Take(limit).ToList();
                    return Task.FromResult<object>(new
                    {
                        count = ids.Count,
                        incidentsDirectory = DiagnosticIncidentService.GetDefaultIncidentsDirectory(),
                        incidents = ids,
                    });
                }),
            new("get_drive_status",
                "Measured system-drive telemetry (total/free/used). Returns an explicit unavailable reason instead of zeros when measurement fails.",
                """{"type":"object","properties":{},"required":[]}""",
                (args, _) =>
                {
                    var drive = DriveTelemetryService.GetSystemDriveTelemetry();
                    object payload = drive.MeasurementSucceeded
                        ? new
                        {
                            driveLetter = drive.DriveLetter,
                            volumeLabel = drive.VolumeLabel,
                            totalBytes = drive.TotalBytes,
                            freeBytes = drive.FreeBytes,
                            usedBytes = Math.Max(0, drive.TotalBytes - drive.FreeBytes),
                        }
                        : new { unavailable = "system drive telemetry could not be measured" };
                    return Task.FromResult<object>(payload);
                }),
            new("get_volume_accounting",
                "Balancing volume receipt: measured lines plus the named Unaccounted gap. Optionally supply a scanned root's snapshot entries via rootPath.",
                """{"type":"object","properties":{"rootPath":{"type":"string"}},"required":[]}""",
                (args, _) =>
                {
                    string root = GetString(args, "rootPath") ?? Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
                    var statement = VolumeAccountingService.ProbeVolume(root);
                    return Task.FromResult<object>(new
                    {
                        rootPath = DiagnosticRedactor.RedactPath(statement.RootPath),
                        totalBytes = statement.TotalBytes,
                        freeBytes = statement.FreeBytes,
                        usedBytes = statement.UsedBytes,
                        unaccountedBytes = statement.UnaccountedBytes,
                        balances = statement.Balances,
                        lines = statement.Lines.Select(l => new
                        {
                            name = l.Name,
                            bytes = l.Bytes,
                            note = string.IsNullOrEmpty(l.Note) ? null : DiagnosticRedactor.Redact(l.Note),
                            countedInBalance = l.CountedInBalance,
                        }).ToList(),
                    });
                }),
            new("find_duplicates",
                "Exact duplicate totals for a folder (size+SHA-256). Report-only; use plan_cleanup to act.",
                """{"type":"object","properties":{"rootPath":{"type":"string"},"minBytes":{"type":"integer","default":1048576}},"required":["rootPath"]}""",
                async (args, ct) =>
                {
                    string root = RequireString(args, "rootPath");
                    long minBytes = Math.Max(0, GetInt(args, "minBytes", 1024 * 1024));
                    var result = await DuplicateFileService.FindDuplicatesAsync(
                        new[] { root }, minBytes, progress: null, ct: ct).ConfigureAwait(false);
                    return new
                    {
                        rootPath = DiagnosticRedactor.RedactPath(root),
                        duplicateGroups = result.Groups.Count,
                        redundantFiles = result.TotalDuplicateFilesCount,
                        wastedBytes = result.TotalWastedBytes,
                        filesScanned = result.TotalScannedFiles,
                    };
                }),
            new("find_near_duplicate_images",
                "Perceptual (dHash) near-duplicate image groups. Report-only; a perceptual match is not proof of identity.",
                """{"type":"object","properties":{"rootPath":{"type":"string"},"minBytes":{"type":"integer","default":0}},"required":["rootPath"]}""",
                async (args, ct) =>
                {
                    string root = RequireString(args, "rootPath");
                    long minBytes = Math.Max(0, GetInt(args, "minBytes", 0));
                    var snapshot = await FolderScanHistoryService.ScanFolderAsync(root, ct).ConfigureAwait(false);
                    var images = snapshot.Entries
                        .Where(e => e.SizeBytes >= minBytes)
                        .Select(e => Path.Combine(snapshot.RootPath, e.RelativePath))
                        .Where(NearDuplicateImageService.IsImagePath)
                        .ToList();
                    var groups = await NearDuplicateImageService.FindNearDuplicatesAsync(images, cancellationToken: ct).ConfigureAwait(false);
                    return new
                    {
                        rootPath = DiagnosticRedactor.RedactPath(root),
                        imageFiles = images.Count,
                        groups = groups.Select(g => new
                        {
                            files = g.Files.Select(f => new
                            {
                                path = DiagnosticRedactor.RedactPath(f.FilePath),
                                sizeBytes = f.SizeBytes,
                                hammingToReference = f.HammingToReference,
                            }).ToList(),
                        }).ToList(),
                    };
                }),
            new("list_steam_libraries",
                "Steam libraries and games with measured install vs Steam-reported sizes and shader-cache totals. Shader cache is the only reclaimable part.",
                """{"type":"object","properties":{"measure":{"type":"boolean","default":true}},"required":[]}""",
                async (args, ct) =>
                {
                    var result = await SteamLibraryService.ScanSteamAsync(
                        steamRootOverride: null,
                        measure: GetBool(args, "measure", defaultValue: true),
                        cancellationToken: ct).ConfigureAwait(false);
                    return new
                    {
                        found = result.SteamRoot != null,
                        libraries = result.LibraryPaths.Select(DiagnosticRedactor.RedactPath).ToList(),
                        games = result.Games.Select(g => new
                        {
                            appId = g.AppId,
                            name = g.Name,
                            reportedBytes = g.ReportedSizeBytes,
                            measuredBytes = g.MeasuredInstallBytes,
                            shaderCacheBytes = g.ShaderCacheBytes,
                            workshopBytes = g.WorkshopBytes,
                        }).ToList(),
                        notes = result.Notes,
                    };
                }),
            new("get_reclaim_opportunities",
                "Top reclaim opportunities for a folder ranked by the explainable Reclaim Score (advisory sorting only; safety tiers still gate deletion).",
                """{"type":"object","properties":{"rootPath":{"type":"string"},"top":{"type":"integer","default":25}},"required":["rootPath"]}""",
                async (args, ct) =>
                {
                    string root = RequireString(args, "rootPath");
                    int top = Math.Clamp(GetInt(args, "top", 25), 1, 100);
                    var snapshot = await FolderScanHistoryService.ScanFolderAsync(root, ct).ConfigureAwait(false);
                    var sizes = snapshot.Entries.Select(e => e.SizeBytes).ToList();
                    var scored = snapshot.Entries
                        .Select(entry =>
                        {
                            var inputs = ReclaimScoreService.CreateInputsForFile(
                                Path.Combine(snapshot.RootPath, entry.RelativePath),
                                ReclaimScoreService.ComputeSizePercentile(sizes, entry.SizeBytes),
                                entry.LastAccessUtc == default ? null : entry.LastAccessUtc,
                                lastUsedEstimated: entry.LastAccessUtc == entry.LastWriteUtc,
                                regenerable: null,
                                duplicateExists: null);
                            var result = ReclaimScoreService.Evaluate(inputs);
                            return new
                            {
                                relativePath = entry.RelativePath,
                                sizeBytes = entry.SizeBytes,
                                score = result.Score,
                                confidence = result.Confidence.ToString(),
                                missingSignals = result.MissingSignals,
                            };
                        })
                        .Where(s => s.score.HasValue)
                        .OrderByDescending(s => s.score)
                        .ThenByDescending(s => s.sizeBytes)
                        .Take(top)
                        .ToList();
                    return new { rootPath = DiagnosticRedactor.RedactPath(root), scannedFiles = snapshot.FileCount, opportunities = scored };
                }),
            new("diff_scan_history",
                "Diff the two most recent snapshots of a folder (added/removed/changed with byte totals).",
                """{"type":"object","properties":{"rootPath":{"type":"string"}},"required":["rootPath"]}""",
                (args, _) =>
                {
                    string root = RequireString(args, "rootPath");
                    var snapshots = FolderScanHistoryService.LoadSnapshots(root);
                    if (snapshots.Count < 2)
                    {
                        return Task.FromResult<object>(new
                        {
                            rootPath = DiagnosticRedactor.RedactPath(root),
                            unavailable = snapshots.Count == 0
                                ? "no snapshots exist for this folder yet"
                                : "only one snapshot exists; scan the folder again to diff",
                            snapshotCount = snapshots.Count,
                        });
                    }

                    var diff = FolderScanHistoryService.Diff(snapshots[^2], snapshots[^1]);
                    return Task.FromResult<object>(new
                    {
                        rootPath = DiagnosticRedactor.RedactPath(root),
                        fromUtc = snapshots[^2].CreatedUtc.ToString("o"),
                        toUtc = snapshots[^1].CreatedUtc.ToString("o"),
                        netChangeBytes = diff.NetChangeBytes,
                        addedCount = diff.Added.Count,
                        removedCount = diff.Removed.Count,
                        changedCount = diff.Changed.Count,
                        unchangedCount = diff.UnchangedCount,
                        topGrowing = diff.Changed
                            .Where(c => c.SizeDeltaBytes > 0)
                            .OrderByDescending(c => c.SizeDeltaBytes)
                            .Take(10)
                            .Select(c => new { path = c.RelativePath, deltaBytes = c.SizeDeltaBytes })
                            .ToList(),
                    });
                }),
            new("list_scan_history",
                "Saved folder scan snapshots for a root path, oldest first.",
                """{"type":"object","properties":{"rootPath":{"type":"string"}},"required":["rootPath"]}""",
                (args, _) =>
                {
                    string root = RequireString(args, "rootPath");
                    var snapshots = FolderScanHistoryService.LoadSnapshots(root)
                        .Select(s => new
                        {
                            createdUtc = s.CreatedUtc.ToString("o"),
                            totalBytes = s.TotalBytes,
                            fileCount = s.FileCount,
                            refusedCount = s.RefusedCount,
                        })
                        .ToList();
                    return Task.FromResult<object>(new { rootPath = DiagnosticRedactor.RedactPath(root), snapshots });
                }),
            new("plan_cleanup",
                "Create a cleanup plan (dry-run). Returns a planId and one-time confirmation code. Nothing is deleted until execute_plan is called with that code.",
                """{"type":"object","properties":{"scopeId":{"type":"string"},"scopeName":{"type":"string"},"directories":{"type":"array","items":{"type":"string"}},"recycleBin":{"type":"boolean","default":true}},"required":["directories"]}""",
                (args, ct) =>
                {
                    var dirs = GetStringArray(args, "directories");
                    if (dirs.Count == 0)
                    {
                        throw new ArgumentException("directories must contain at least one path");
                    }

                    var created = AgentPlanService.CreatePlan(
                        scopeId: GetString(args, "scopeId") ?? "agent-plan",
                        scopeName: GetString(args, "scopeName") ?? "Agent cleanup plan",
                        directories: dirs,
                        source: "mcp:plan_cleanup",
                        sendToRecycleBin: GetBool(args, "recycleBin", defaultValue: true),
                        cancellationToken: ct);
                    return Task.FromResult<object>(PlanSummary(created));
                }),
            new("execute_plan",
                "Execute a previously created plan. Requires the planId and its one-time confirmation code. Plans are single-use and expire. The code is issued to the calling agent itself; a human principal should review the plan's scope and totals before execution.",
                """{"type":"object","properties":{"planId":{"type":"string"},"confirmationCode":{"type":"string"}},"required":["planId","confirmationCode"]}""",
                async (args, ct) =>
                {
                    string planId = RequireString(args, "planId");
                    string code = RequireString(args, "confirmationCode");
                    var result = await AgentPlanService.ExecutePlanAsync(planId, code, "mcp:execute_plan", cancellationToken: ct).ConfigureAwait(false);
                    return new
                    {
                        success = result.Success,
                        errorCode = result.ErrorCode,
                        error = result.Error,
                        freedBytes = result.FreedBytes,
                        filesDeleted = result.FilesDeleted,
                        filesFailed = result.FilesFailed,
                    };
                }),
        };
    }

    private static object PlanSummary(AgentPlanCreated created)
    {
        var record = created.Record;
        long eligibleBytes = record.Actions
            .Where(a => a.Action is WinTempCleaner.Core.Cleaning.IntendedCleanupAction.DeletePermanently
                or WinTempCleaner.Core.Cleaning.IntendedCleanupAction.MoveToRecycleBin)
            .Sum(a => a.SizeBytes);
        int eligibleCount = record.Actions.Count(a => a.Action is WinTempCleaner.Core.Cleaning.IntendedCleanupAction.DeletePermanently
            or WinTempCleaner.Core.Cleaning.IntendedCleanupAction.MoveToRecycleBin);
        return new
        {
            planId = record.PlanId,
            confirmationCode = created.ConfirmationCode,
            scopeId = record.ScopeId,
            scopeName = record.ScopeName,
            expiresUtc = record.ExpiresUtc.ToString("o"),
            eligibleFiles = eligibleCount,
            eligibleBytes,
            totalActions = record.Actions.Count,
        };
    }

    private static string? GetString(JsonElement args, string name) =>
        args.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static string RequireString(JsonElement args, string name) =>
        GetString(args, name) ?? throw new ArgumentException($"Missing required string argument: {name}");

    private static bool GetBool(JsonElement args, string name, bool defaultValue = false) =>
        args.TryGetProperty(name, out var el) && el.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? el.GetBoolean()
            : defaultValue;

    private static int GetInt(JsonElement args, string name, int defaultValue) =>
        args.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int value)
            ? value
            : defaultValue;

    private static List<string> GetStringArray(JsonElement args, string name)
    {
        var result = new List<string>();
        if (args.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } s)
                {
                    result.Add(s);
                }
            }
        }

        return result;
    }
}
