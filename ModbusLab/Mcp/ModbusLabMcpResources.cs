using ModelContextProtocol.Server;
using System.ComponentModel;

namespace ModbusLab.Mcp;

[McpServerResourceType]
public sealed class ModbusLabMcpResources(IModbusLabMcpFacade facade)
{
    [McpServerResource(UriTemplate = "modbuslab://project", Name = "ModbusLab project", MimeType = "application/json"), Description("Active ModbusLab project summary.")]
    public Task<string> Project(CancellationToken cancellationToken) => facade.GetProjectSummaryAsync(cancellationToken);

    [McpServerResource(UriTemplate = "modbuslab://servers", Name = "ModbusLab servers", MimeType = "application/json"), Description("Configured ModbusLab server list.")]
    public Task<string> Servers(CancellationToken cancellationToken) => facade.ListServersAsync(cancellationToken);

    [McpServerResource(UriTemplate = "modbuslab://selected-server", Name = "Selected ModbusLab server", MimeType = "application/json"), Description("Currently selected ModbusLab server.")]
    public Task<string> SelectedServer(CancellationToken cancellationToken) => facade.GetSelectedServerAsync(cancellationToken);

    [McpServerResource(UriTemplate = "modbuslab://diagnostics", Name = "ModbusLab diagnostics", MimeType = "application/json"), Description("Runtime diagnostics for the selected server.")]
    public Task<string> Diagnostics(CancellationToken cancellationToken) => facade.GetRuntimeDiagnosticsAsync(null, cancellationToken);
}
