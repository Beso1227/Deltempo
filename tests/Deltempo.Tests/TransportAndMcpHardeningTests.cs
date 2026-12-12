using System.IO;
using System.Text;
using System.Text.Json;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins transport/protocol hardening:
///  - MCP server survives valid-JSON non-object lines (previously TryGetProperty
///    threw outside the dispatch guard and killed the loop);
///  - Ollama endpoints are composed from scheme/host/port only (userinfo/path/query
///    tricks cannot retarget prompts), at validation AND at send time;
///  - a non-loopback Ollama endpoint warns instead of silently exfiltrating prompts.
/// </summary>
public class TransportAndMcpHardeningTests
{
    private static async Task<string?> Handle(string line)
    {
        using var diagnostics = new StringWriter();
        return await McpServerService.HandleLineAsync(line, diagnostics, CancellationToken.None);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"x\"")]
    [InlineData("123")]
    [InlineData("null")]
    [InlineData("true")]
    public async Task Mcp_NonObjectLine_ReturnsInvalidRequest(string line)
    {
        string? response = await Handle(line);

        Assert.NotNull(response);
        using var doc = JsonDocument.Parse(response);
        Assert.Equal(-32600, doc.RootElement.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task Mcp_ServerKeepsServingAfterMalformedLines()
    {
        using var diagnostics = new StringWriter();
        var input = new StringReader("[]\nnot json\n{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"ping\"}\n");
        var output = new StringWriter();

        int exit = await McpServerService.RunAsync(input, output, diagnostics, CancellationToken.None);

        Assert.Equal(0, exit);
        string text = output.ToString();
        Assert.Contains("\"id\":7", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mcp_OversizeLine_IsDrainedAndLoopKeepsServing()
    {
        string oversize = new('x', 2 * 1024 * 1024);
        using var diagnostics = new StringWriter();
        var input = new StringReader(oversize + "\n{\"jsonrpc\":\"2.0\",\"id\":9,\"method\":\"ping\"}\n");
        var output = new StringWriter();

        int exit = await McpServerService.RunAsync(input, output, diagnostics, CancellationToken.None);

        Assert.Equal(0, exit);
        string text = output.ToString();
        Assert.Contains("\"id\":9", text, StringComparison.Ordinal);
        Assert.DoesNotContain(oversize, text, StringComparison.Ordinal);
    }

    [Fact]
    public void OllamaBaseUri_LoopbackAndLanOrigins_AreAccepted()
    {
        Assert.Equal("http://localhost:11434/", AiProviderClient.ResolveOllamaBaseUri("http://localhost:11434").AbsoluteUri);
        Assert.Equal("http://192.168.1.10:11434/", AiProviderClient.ResolveOllamaBaseUri("http://192.168.1.10:11434").AbsoluteUri); // DevSkim: ignore DS137138
        Assert.Equal("http://localhost:11434/", AiProviderClient.ResolveOllamaBaseUri(null).AbsoluteUri);
    }

    [Theory]
    [InlineData("http://localhost:11434@evil.example")]
    [InlineData("http://localhost:11434/some/path")]
    [InlineData("http://localhost:11434?x=1")]
    [InlineData("http://localhost:11434#frag")]
    [InlineData("ftp://localhost:11434")]
    [InlineData("not a uri")]
    public void OllamaBaseUri_RetargetingShapes_AreRefused(string endpoint)
    {
        Assert.Throws<InvalidOperationException>(() => AiProviderClient.ResolveOllamaBaseUri(endpoint));
    }

    [Fact]
    public void Validator_OllamaUserInfo_IsError()
    {
        var issues = AiSettingsValidator.Validate("Ollama", apiKey: null, ollamaEndpoint: "http://localhost:11434@evil.example");

        Assert.Contains(issues, i => i.Field == AiSettingsValidator.FieldEndpoint && i.IsError);
    }

    [Fact]
    public void Validator_OllamaNonLoopback_IsWarningNotError()
    {
        var issues = AiSettingsValidator.Validate("Ollama", apiKey: null, ollamaEndpoint: "http://192.168.1.10:11434"); // DevSkim: ignore DS137138

        Assert.Contains(issues, i => i.Field == AiSettingsValidator.FieldEndpoint && !i.IsError);
        Assert.DoesNotContain(issues, i => i.Field == AiSettingsValidator.FieldEndpoint && i.IsError);
    }

    [Fact]
    public void Validator_OllamaLoopback_NoEndpointIssues()
    {
        var issues = AiSettingsValidator.Validate("Ollama", apiKey: null, ollamaEndpoint: "http://localhost:11434");

        Assert.DoesNotContain(issues, i => i.Field == AiSettingsValidator.FieldEndpoint);
    }
}
