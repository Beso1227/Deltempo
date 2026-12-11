using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        string? line;
        while ((line = await input.ReadLineAsync(cancellationToken).ConfigureAwait(false)) != null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            string? response = await HandleLineAsync(line, diagnostics, cancellationToken).ConfigureAwait(false);
            if (response != null)
            {
                await output.WriteLineAsync(response).ConfigureAwait(false);
                await output.FlushAsync().ConfigureAwait(false);
            }
        }

        return 0;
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
            await diagnostics.WriteLineAsync($"[deltempo-mcp] unparseable line: {ex.Message}").ConfigureAwait(false);
            return Error(null, -32700, "Parse error");
        }

        using (document)
        {
            var root = document.RootElement;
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
                await diagnostics.WriteLineAsync($"[deltempo-mcp] {method} failed: {ex.Message}").ConfigureAwait(false);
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
                "Execute a previously created plan. Requires the planId and its one-time confirmation code. Plans are single-use and expire.",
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
