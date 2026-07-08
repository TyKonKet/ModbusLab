using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModbusLab.Models;
using System.Net;

namespace ModbusLab.Mcp;

public sealed class McpHostService(IModbusLabMcpFacade facade)
{
    private WebApplication? _app;
    private Task? _runTask;

    public bool IsRunning => _app is not null && _runTask is not null && !_runTask.IsCompleted;
    public string? LastError { get; private set; }
    public string Endpoint { get; private set; } = "";

    public async Task RestartAsync(McpSettings settings)
    {
        await StopAsync().ConfigureAwait(false);
        if (!settings.Enabled)
        {
            LastError = null;
            Endpoint = "";
            McpDiagnosticLog.Add("mcp_host", true, "MCP disabled.");
            return;
        }

        try
        {
            Endpoint = $"http://127.0.0.1:{settings.Port}/mcp";
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
            {
                Args = [],
                ApplicationName = typeof(McpHostService).Assembly.FullName
            });
            builder.WebHost.UseUrls($"http://127.0.0.1:{settings.Port}");
            builder.Services.AddSingleton(facade);
            builder.Services.AddMcpServer(options =>
                {
                    options.ServerInfo = new()
                    {
                        Name = "ModbusLab",
                        Version = typeof(McpHostService).Assembly.GetName().Version?.ToString() ?? "1.0.0"
                    };
                    options.ServerInstructions = "Local-only MCP server for controlling the running ModbusLab WPF application. Mutating tools support dryRun where useful.";
                })
                .WithHttpTransport()
                .WithToolsFromAssembly()
                .WithResourcesFromAssembly();

            var app = builder.Build();
            app.Use(async (context, next) =>
            {
                if (!IsLoopback(context.Connection.RemoteIpAddress))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsync("MCP is available only on loopback.").ConfigureAwait(false);
                    return;
                }

                if (settings.RequireToken)
                {
                    var expected = $"Bearer {settings.AccessToken}";
                    var actual = context.Request.Headers.Authorization.ToString();
                    if (!string.Equals(actual, expected, StringComparison.Ordinal))
                    {
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        await context.Response.WriteAsync("Missing or invalid MCP access token.").ConfigureAwait(false);
                        return;
                    }
                }

                await next().ConfigureAwait(false);
            });
            app.MapGet("/health", () => Results.Ok(new { ok = true, endpoint = Endpoint }));
            app.MapMcp("/mcp");

            await app.StartAsync().ConfigureAwait(false);
            _app = app;
            _runTask = app.WaitForShutdownAsync();
            LastError = null;
            McpDiagnosticLog.Add("mcp_host", true, $"MCP listening at {Endpoint}.");
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            McpDiagnosticLog.Add("mcp_host", false, ex.Message);
            await StopAsync().ConfigureAwait(false);
        }
    }

    public async Task StopAsync()
    {
        var app = _app;
        _app = null;
        if (app is null)
        {
            return;
        }

        try
        {
            await app.StopAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            await app.DisposeAsync().ConfigureAwait(false);
            McpDiagnosticLog.Add("mcp_host", true, "MCP stopped.");
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            McpDiagnosticLog.Add("mcp_host", false, ex.Message);
        }
        finally
        {
            _runTask = null;
        }
    }

    public void StopForShutdown()
    {
        Task.Run(StopAsync).GetAwaiter().GetResult();
    }

    private static bool IsLoopback(IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }

        return IPAddress.IsLoopback(address) ||
               address.Equals(IPAddress.IPv6Loopback) ||
               address.MapToIPv4().Equals(IPAddress.Loopback);
    }
}
