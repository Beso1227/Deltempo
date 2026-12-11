using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Services;

namespace WinTempCleaner.Cli;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
        }

        // Fault capture: any unexpected failure becomes a local incident
        // bundle plus a concise, professional message (or structured
        // JSON in machine modes). Diagnostics never upload anything.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                DiagnosticIncidentService.Capture(ex, "cli-appdomain", DiagnosticSeverity.Fatal);
            }
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            DiagnosticIncidentService.Capture(e.Exception, "cli-task", DiagnosticSeverity.Background);
            e.SetObserved();
        };

        try
        {
            // System integration (PATH, App Paths registry, PowerShell profiles) is strictly
            // opt-in: only the explicit `deltempo register` command mutates the host. No other
            // invocation writes outside the application's own data directories.
            if (args.Length > 0 && args[0].Equals("register", StringComparison.OrdinalIgnoreCase))
            {
                return await CliRegistrationService.HandleRegisterCommandAsync(args);
            }

            // If no args passed in console, print help
            if (args.Length == 0)
            {
                args = new[] { "help" };
            }

            return await CliRunner.RunAsync(args);
        }
        catch (OperationCanceledException)
        {
            return 130;
        }
        catch (Exception ex)
        {
            var incident = DiagnosticIncidentService.Capture(ex, "cli", DiagnosticSeverity.Recoverable);
            bool isMcp = args.Length > 0 && string.Equals(args[0], "mcp", StringComparison.OrdinalIgnoreCase);
            bool isJson = isMcp || args.Any(a => string.Equals(a, "--json", StringComparison.OrdinalIgnoreCase) ||
                                         string.Equals(a, "-j", StringComparison.OrdinalIgnoreCase));
            if (isMcp)
            {
                // stdout is the MCP protocol channel: failures go to
                // stderr only, never as decoration on stdout.
                Console.Error.WriteLine($"[deltempo] incident {incident.IncidentId} ({incident.ErrorCode}): {incident.Message}");
                return 1;
            }
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    error = "unhandled",
                    errorCode = incident.ErrorCode,
                    incidentId = incident.IncidentId,
                    message = incident.Message,
                    diagnosticsDirectory = incident.BundleDirectory,
                }));
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("  [X] Something went wrong while running this command.");
                Console.ResetColor();
                Console.WriteLine($"      Incident ID: {incident.IncidentId}");
                if (!string.IsNullOrEmpty(incident.BundleDirectory))
                {
                    Console.WriteLine($"      Diagnostics: {incident.BundleDirectory}");
                }
                Console.WriteLine("      Run `deltempo diagnostics show <id>` for details, or report it on GitHub.");
            }
            return 1;
        }
    }
}
