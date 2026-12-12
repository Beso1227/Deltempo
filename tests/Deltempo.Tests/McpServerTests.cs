using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class McpServerTests : IDisposable
{
    private readonly string _sandboxDir;

    public McpServerTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_Mcp_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
        File.WriteAllBytes(Path.Combine(_sandboxDir, "sample.bin"), new byte[1024]);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            if (Directory.Exists(_sandboxDir))
            {
                Directory.Delete(_sandboxDir, recursive: true);
            }
        }
        catch
        {
            // Best-effort sandbox cleanup.
        }
    }

    private static async Task<JsonElement> CallAsync(string requestJson)
    {
        using var diagnostics = new StringWriter();
        string? response = await McpServerService.HandleLineAsync(requestJson, diagnostics, default);
        Assert.NotNull(response);
        using var doc = JsonDocument.Parse(response!);
        return doc.RootElement.Clone();
    }

    [Fact]
    public async Task Initialize_ReturnsProtocolAndServerInfo()
    {
        var response = await CallAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""");

        Assert.Equal(1, response.GetProperty("id").GetInt32());
        var result = response.GetProperty("result");
        Assert.Equal(McpServerService.ProtocolVersion, result.GetProperty("protocolVersion").GetString());
        Assert.Equal("deltempo", result.GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.True(result.GetProperty("capabilities").TryGetProperty("tools", out _));
    }

    [Fact]
    public async Task ToolsList_ContainsHealthAndPlanTools()
    {
        var response = await CallAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        var tools = response.GetProperty("result").GetProperty("tools");

        Assert.Equal(JsonValueKind.Array, tools.ValueKind);
        bool hasHealth = false, hasPlan = false, hasExecute = false;
        foreach (var tool in tools.EnumerateArray())
        {
            string name = tool.GetProperty("name").GetString() ?? string.Empty;
            hasHealth |= name == "get_health_report";
            hasPlan |= name == "plan_cleanup";
            hasExecute |= name == "execute_plan";
            Assert.True(tool.TryGetProperty("inputSchema", out _), $"tool {name} must declare inputSchema");
        }

        Assert.True(hasHealth && hasPlan && hasExecute, "Expected health, plan, and execute tools.");
    }

    [Fact]
    public async Task ToolsList_ContainsAllAgentTools()
    {
        var response = await CallAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        var names = response.GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(t => t.GetProperty("name").GetString())
            .ToHashSet(StringComparer.Ordinal);

        foreach (string expected in new[]
                 {
                     "get_health_report", "get_drive_status", "get_volume_accounting",
                     "list_scan_history", "diff_scan_history", "find_duplicates",
                     "find_near_duplicate_images", "list_steam_libraries",
                     "get_reclaim_opportunities", "get_recent_errors",
                     "plan_cleanup", "execute_plan",
                 })
        {
            Assert.Contains(expected, names);
        }
    }

    [Fact]
    public void BuildConnectionPrompt_ContainsCopyPasteInstructions()
    {
        string prompt = McpServerService.BuildConnectionPrompt(@"C:\Users\test\AppData\Local\Deltempo\bin\deltempo_cli.exe");

        Assert.Contains("Connect Deltempo to yourself via MCP", prompt, StringComparison.Ordinal);
        Assert.Contains("deltempo_cli.exe", prompt, StringComparison.Ordinal);
        Assert.Contains("[\"mcp\"]", prompt, StringComparison.Ordinal);
        Assert.Contains("get_health_report", prompt, StringComparison.Ordinal);
        Assert.Contains("deltempo register --status", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolsCall_HealthReportReturnsStructuredContent()
    {
        string escapedRoot = _sandboxDir.Replace("\\", "\\\\");
        string request = "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"get_health_report\",\"arguments\":{\"rootPath\":\"" + escapedRoot + "\"}}}";
        var response = await CallAsync(request);

        var result = response.GetProperty("result");
        Assert.False(result.GetProperty("isError").GetBoolean());
        var structured = result.GetProperty("structuredContent");
        Assert.Equal("pc-health-report/v1", structured.GetProperty("schema").GetString());
    }

    [Fact]
    public async Task UnknownMethod_ReturnsJsonRpcError()
    {
        var response = await CallAsync("""{"jsonrpc":"2.0","id":4,"method":"no/such/method"}""");

        Assert.Equal(-32601, response.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task UnknownTool_ReturnsInvalidParams()
    {
        var response = await CallAsync("""{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"nope_tool","arguments":{}}}""");

        Assert.Equal(-32602, response.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task UnparseableLine_ReturnsParseErrorWithoutThrowing()
    {
        using var diagnostics = new StringWriter();
        string? response = await McpServerService.HandleLineAsync("{not json", diagnostics, TestContext.Current.CancellationToken);

        Assert.NotNull(response);
        using var doc = JsonDocument.Parse(response!);
        Assert.Equal(-32700, doc.RootElement.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Contains("unparseable", diagnostics.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StdioLoop_EveryOutputLineIsValidJsonRpc()
    {
        string input =
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""" + "\n" +
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""" + "\n" +
            """{"jsonrpc":"2.0","id":2,"method":"ping"}""" + "\n" +
            """{"jsonrpc":"2.0","id":3,"method":"tools/list"}""" + "\n";

        using var reader = new StringReader(input);
        using var output = new StringWriter();
        using var diagnostics = new StringWriter();

        int exit = await McpServerService.RunAsync(reader, output, diagnostics, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, exit);
        string[] lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length); // initialize + ping + tools/list; notification gets no reply
        foreach (string line in lines)
        {
            using var doc = JsonDocument.Parse(line);
            Assert.Equal("2.0", doc.RootElement.GetProperty("jsonrpc").GetString());
        }
    }
}
