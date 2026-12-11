using System;
using System.IO;
using System.Threading.Tasks;

namespace WinTempCleaner.Services;

/// <summary>
/// `deltempo mcp` — runs the stdio MCP server. This handler must
/// never write decoration to stdout: stdout IS the protocol
/// channel. The leading blank line and trailing flush in
/// CliRunner.RunAsync are newline-only (whitespace lines are
/// skipped by JSON-RPC readers), and all server diagnostics go
/// to stderr via the McpServerService writer parameter.
/// </summary>
public static partial class CliRunner
{
    private static async Task<int> HandleMcpAsync(string[] args)
    {
        return await McpServerService.RunAsync(Console.In, Console.Out, Console.Error).ConfigureAwait(false);
    }
}
