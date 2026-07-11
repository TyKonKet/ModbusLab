using ModelContextProtocol.Server;
using System.ComponentModel;

namespace ModbusLab.Mcp;

[McpServerToolType]
public sealed class ModbusLabMcpTools(IModbusLabMcpFacade facade)
{
    [McpServerTool(Name = "modbuslab_project_summary", Title = "Get ModbusLab project summary", ReadOnly = true), Description("Returns the active project path, MCP settings summary, selected server and recent MCP diagnostics.")]
    public Task<string> ProjectSummary(CancellationToken cancellationToken) => facade.GetProjectSummaryAsync(cancellationToken);

    [McpServerTool(Name = "modbuslab_list_servers", Title = "List ModbusLab servers", ReadOnly = true), Description("Lists all configured servers with runtime state and rule/watch counts.")]
    public Task<string> ListServers(CancellationToken cancellationToken) => facade.ListServersAsync(cancellationToken);

    [McpServerTool(Name = "modbuslab_selected_server", Title = "Get selected ModbusLab server", ReadOnly = true), Description("Returns the server currently selected in the ModbusLab UI.")]
    public Task<string> SelectedServer(CancellationToken cancellationToken) => facade.GetSelectedServerAsync(cancellationToken);

    [McpServerTool(Name = "modbuslab_server_settings", Title = "Get server settings", ReadOnly = true), Description("Returns persistent settings and runtime state for a server.")]
    public Task<string> ServerSettings([Description("Server id or name. Empty uses selected server.")] string? server, CancellationToken cancellationToken) => facade.GetServerSettingsAsync(server, cancellationToken);

    [McpServerTool(Name = "modbuslab_read_memory", Title = "Read memory slice", ReadOnly = true), Description("Reads a bit or register memory slice. Count is capped at 500.")]
    public Task<string> ReadMemory(
        [Description("Server id or name. Empty uses selected server.")] string? server,
        [Description("Memory area: Coils, DiscreteInputs, HoldingRegisters, or InputRegisters.")] string area,
        [Description("Zero-based start address.")] int start,
        [Description("Number of items to read.")] int count,
        CancellationToken cancellationToken) => facade.GetMemorySliceAsync(server, area, start, count, cancellationToken);

    [McpServerTool(Name = "modbuslab_list_watches", Title = "List watches", ReadOnly = true), Description("Lists watches for a server and refreshes their current formatted values.")]
    public Task<string> ListWatches([Description("Server id or name. Empty uses selected server.")] string? server, CancellationToken cancellationToken) => facade.GetWatchesAsync(server, cancellationToken);

    [McpServerTool(Name = "modbuslab_list_rules", Title = "List automation rules", ReadOnly = true), Description("Returns simulation rules, fault rules and write reactions for a server.")]
    public Task<string> ListRules([Description("Server id or name. Empty uses selected server.")] string? server, CancellationToken cancellationToken) => facade.GetAutomationRulesAsync(server, cancellationToken);

    [McpServerTool(Name = "modbuslab_runtime_diagnostics", Title = "Get runtime diagnostics", ReadOnly = true), Description("Returns metrics, clients, blocks, logs and MCP diagnostics for a server.")]
    public Task<string> RuntimeDiagnostics([Description("Server id or name. Empty uses selected server.")] string? server, CancellationToken cancellationToken) => facade.GetRuntimeDiagnosticsAsync(server, cancellationToken);

    [McpServerTool(Name = "modbuslab_mcp_status", Title = "Get MCP status", ReadOnly = true), Description("Returns MCP settings, host status and recent MCP diagnostic calls.")]
    public Task<string> McpStatus(CancellationToken cancellationToken) => facade.GetMcpStatusAsync(cancellationToken);

    [McpServerTool(Name = "modbuslab_select_server", Title = "Select server", Destructive = false, Idempotent = true), Description("Selects a server in the ModbusLab UI.")]
    public Task<string> SelectServer([Description("Server id or name.")] string server, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.SelectServerAsync(server, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_create_server", Title = "Create server", Destructive = false), Description("Creates a new ModbusLab server with basic endpoint settings. Use port 0 to assign the next available test port.")]
    public Task<string> CreateServer(
        [Description("Server name. Empty uses an automatic name.")] string? name,
        [Description("Bind address. Empty uses 0.0.0.0.")] string? bindAddress,
        [Description("Port number. Use 0 to assign the next available test port.")] int port,
        [Description("When true, validates the operation without changing state.")] bool dryRun,
        CancellationToken cancellationToken) => facade.CreateServerAsync(name, bindAddress, port, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_clone_server", Title = "Clone server", Destructive = false), Description("Clones an existing server, preserving settings, memory, watches and rules while assigning a new id and free port.")]
    public Task<string> CloneServer(
        [Description("Source server id or name.")] string server,
        [Description("Optional clone name. Empty uses '<source> copy'.")] string? name,
        [Description("When true, validates the operation without changing state.")] bool dryRun,
        CancellationToken cancellationToken) => facade.CloneServerAsync(server, name, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_delete_server", Title = "Delete server", Destructive = true), Description("Deletes a server by id or name after stopping it and its simulation engine.")]
    public Task<string> DeleteServer(
        [Description("Server id or name to delete.")] string server,
        [Description("When true, validates the operation without changing state.")] bool dryRun,
        CancellationToken cancellationToken) => facade.DeleteServerAsync(server, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_update_server_settings", Title = "Update server settings", Destructive = false), Description("Updates server settings from a JSON payload. Stop the server before applying changes. Supported fields include Name, BindAddress, Port, UnitId, ClearUnitId, ByteOrder, WordOrder, WriteMode, ReactionTriggerScope, StartupMemoryMode, ResponseDelayMs, MaxRequestsPerSecond, LogCapacity, AddressBase, ShowClassicAddresses.")]
    public Task<string> UpdateServerSettings(
        [Description("Server id or name. Empty uses selected server.")] string? server,
        [Description("Server settings update JSON payload. Omitted fields keep current values.")] string settingsJson,
        [Description("When true, validates the operation without changing state.")] bool dryRun,
        CancellationToken cancellationToken) => facade.UpdateServerSettingsAsync(server, settingsJson, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_update_mcp_settings", Title = "Update MCP settings", Destructive = true), Description("Updates MCP settings from a JSON payload. Supported fields: Enabled, Port, AccessToken, RegenerateToken, RequireToken, AllowMutations. A remote client cannot enable mutations while they are disabled; use the local UI to grant that permission. restartHost=true applies host changes after returning the response and may disconnect this MCP client.")]
    public Task<string> UpdateMcpSettings(
        [Description("MCP settings update JSON payload. Omitted fields keep current values.")] string settingsJson,
        [Description("When true, restarts the MCP host after returning the response. This may disconnect the current client.")] bool restartHost,
        [Description("When true, validates the operation without changing state.")] bool dryRun,
        CancellationToken cancellationToken) => facade.UpdateMcpSettingsAsync(settingsJson, restartHost, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_start_server", Title = "Start server", Destructive = false), Description("Starts a server through the same runtime path used by the UI.")]
    public Task<string> StartServer([Description("Server id or name. Empty uses selected server.")] string? server, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.StartServerAsync(server, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_stop_server", Title = "Stop server", Destructive = false), Description("Stops a server and its simulation engine.")]
    public Task<string> StopServer([Description("Server id or name. Empty uses selected server.")] string? server, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.StopServerAsync(server, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_start_all_servers", Title = "Start all servers", Destructive = false), Description("Starts all configured servers.")]
    public Task<string> StartAllServers([Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.StartAllServersAsync(dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_stop_all_servers", Title = "Stop all servers", Destructive = false), Description("Stops all configured servers and simulations.")]
    public Task<string> StopAllServers([Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.StopAllServersAsync(dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_set_simulation", Title = "Start or stop simulation", Destructive = false), Description("Starts or stops the simulation engine for a server.")]
    public Task<string> SetSimulation([Description("Server id or name. Empty uses selected server.")] string? server, [Description("True starts simulation, false stops it.")] bool running, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.SetSimulationAsync(server, running, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_write_memory", Title = "Write memory", Destructive = true), Description("Writes memory values and applies local write reactions. valuesJson must be a JSON array of booleans for bit areas or ushort values for register areas.")]
    public Task<string> WriteMemory([Description("Server id or name. Empty uses selected server.")] string? server, [Description("Memory area.")] string area, [Description("Zero-based start address.")] int start, [Description("JSON array of values to write.")] string valuesJson, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.WriteMemoryAsync(server, area, start, valuesJson, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_clear_memory", Title = "Clear memory area", Destructive = true), Description("Clears a full memory area and applies local write reactions.")]
    public Task<string> ClearMemory([Description("Server id or name. Empty uses selected server.")] string? server, [Description("Memory area to clear.")] string area, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.ClearMemoryAsync(server, area, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_capture_startup_snapshot", Title = "Capture startup snapshot", Destructive = false), Description("Captures current server memory as startup snapshot and sets restore-snapshot startup mode.")]
    public Task<string> CaptureStartupSnapshot([Description("Server id or name. Empty uses selected server.")] string? server, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.CaptureStartupSnapshotAsync(server, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_write_watch", Title = "Write watch value", Destructive = true), Description("Writes a watch value through the existing typed watch write path.")]
    public Task<string> WriteWatch([Description("Server id or name. Empty uses selected server.")] string? server, [Description("Watch name.")] string watchName, [Description("Formatted value to write.")] string value, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.WriteWatchAsync(server, watchName, value, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_upsert_watch", Title = "Create or update watch", Destructive = false), Description("Adds a watch or updates an existing watch. watchJson is a WatchItem JSON payload.")]
    public Task<string> UpsertWatch([Description("Server id or name. Empty uses selected server.")] string? server, [Description("WatchItem JSON payload.")] string watchJson, [Description("Existing watch name to update. Empty adds a new watch.")] string? existingName, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.UpsertWatchAsync(server, watchJson, existingName, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_delete_watch", Title = "Delete watch", Destructive = true), Description("Deletes a watch by name.")]
    public Task<string> DeleteWatch([Description("Server id or name. Empty uses selected server.")] string? server, [Description("Watch name.")] string watchName, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.DeleteWatchAsync(server, watchName, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_upsert_simulation_rule", Title = "Create or update simulation rule", Destructive = false), Description("Adds or updates a simulation rule. Use index -1 to append.")]
    public Task<string> UpsertSimulationRule([Description("Server id or name. Empty uses selected server.")] string? server, [Description("SimulationRule JSON payload.")] string ruleJson, [Description("Rule index to update, or -1 to add.")] int index, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.UpsertSimulationRuleAsync(server, ruleJson, index, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_delete_simulation_rule", Title = "Delete simulation rule", Destructive = true), Description("Deletes a simulation rule by index.")]
    public Task<string> DeleteSimulationRule([Description("Server id or name. Empty uses selected server.")] string? server, [Description("Rule index.")] int index, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.DeleteSimulationRuleAsync(server, index, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_upsert_fault_rule", Title = "Create or update fault rule", Destructive = false), Description("Adds or updates a fault rule. Use index -1 to append.")]
    public Task<string> UpsertFaultRule([Description("Server id or name. Empty uses selected server.")] string? server, [Description("FaultRule JSON payload.")] string ruleJson, [Description("Rule index to update, or -1 to add.")] int index, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.UpsertFaultRuleAsync(server, ruleJson, index, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_delete_fault_rule", Title = "Delete fault rule", Destructive = true), Description("Deletes a fault rule by index.")]
    public Task<string> DeleteFaultRule([Description("Server id or name. Empty uses selected server.")] string? server, [Description("Rule index.")] int index, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.DeleteFaultRuleAsync(server, index, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_upsert_reaction", Title = "Create or update write reaction", Destructive = false), Description("Adds or updates a write reaction. Use index -1 to append.")]
    public Task<string> UpsertReaction([Description("Server id or name. Empty uses selected server.")] string? server, [Description("WriteReactionRule JSON payload.")] string reactionJson, [Description("Rule index to update, or -1 to add.")] int index, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.UpsertReactionAsync(server, reactionJson, index, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_delete_reaction", Title = "Delete write reaction", Destructive = true), Description("Deletes a write reaction by index.")]
    public Task<string> DeleteReaction([Description("Server id or name. Empty uses selected server.")] string? server, [Description("Rule index.")] int index, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.DeleteReactionAsync(server, index, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_reset_stats", Title = "Reset stats", Destructive = true), Description("Resets runtime metrics for a server.")]
    public Task<string> ResetStats([Description("Server id or name. Empty uses selected server.")] string? server, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.ResetStatsAsync(server, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_clear_logs", Title = "Clear logs", Destructive = true), Description("Clears runtime logs for a server.")]
    public Task<string> ClearLogs([Description("Server id or name. Empty uses selected server.")] string? server, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.ClearLogsAsync(server, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_clear_log_entries", Title = "Clear selected log entries", Destructive = true), Description("Clears selected runtime log entries by key. keysJson must be a JSON string array of log entry keys.")]
    public Task<string> ClearLogEntries([Description("Server id or name. Empty uses selected server.")] string? server, [Description("JSON string array of log entry keys.")] string keysJson, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.ClearLogEntriesAsync(server, keysJson, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_clear_blocks", Title = "Clear block diagnostics", Destructive = true), Description("Clears runtime block diagnostics for a server.")]
    public Task<string> ClearBlocks([Description("Server id or name. Empty uses selected server.")] string? server, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.ClearBlocksAsync(server, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_clear_block_entries", Title = "Clear selected block diagnostics", Destructive = true), Description("Clears selected block diagnostics entries by key. keysJson must be a JSON string array of block entry keys.")]
    public Task<string> ClearBlockEntries([Description("Server id or name. Empty uses selected server.")] string? server, [Description("JSON string array of block diagnostic keys.")] string keysJson, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.ClearBlockEntriesAsync(server, keysJson, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_clear_inactive_clients", Title = "Clear inactive clients", Destructive = true), Description("Removes inactive clients from runtime diagnostics.")]
    public Task<string> ClearInactiveClients([Description("Server id or name. Empty uses selected server.")] string? server, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.ClearInactiveClientsAsync(server, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_disconnect_client", Title = "Disconnect client", Destructive = true), Description("Disconnects an active client by its runtime client key.")]
    public Task<string> DisconnectClient([Description("Server id or name. Empty uses selected server.")] string? server, [Description("Client key from runtime diagnostics.")] string clientKey, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.DisconnectClientAsync(server, clientKey, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_export_server", Title = "Export server", Destructive = false), Description("Exports a server using the ModbusLab server export JSON format.")]
    public Task<string> ExportServer([Description("Server id or name. Empty uses selected server.")] string? server, [Description("Destination file path.")] string path, [Description("When true, validates the operation without writing the file.")] bool dryRun, CancellationToken cancellationToken) => facade.ExportServerAsync(server, path, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_import_server", Title = "Import server", Destructive = false), Description("Imports a ModbusLab server export as a new server.")]
    public Task<string> ImportServer([Description("Source file path.")] string path, [Description("When true, validates the file without importing.")] bool dryRun, CancellationToken cancellationToken) => facade.ImportServerAsync(path, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_reset_rule_hits", Title = "Reset rule hit counters", Destructive = true), Description("Resets runtime hit counters for simulation, fault, or reaction rules. Use index -1 to reset all rules of that kind.")]
    public Task<string> ResetRuleHits([Description("Server id or name. Empty uses selected server.")] string? server, [Description("simulation, fault, or reaction.")] string ruleKind, [Description("Rule index to reset, or -1 for all.")] int index, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.ResetRuleHitsAsync(server, ruleKind, index, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_set_startup_memory_mode", Title = "Set startup memory mode", Destructive = false), Description("Sets server startup memory mode to KeepLastState, ClearOnStartup, or RestoreSnapshot.")]
    public Task<string> SetStartupMemoryMode([Description("Server id or name. Empty uses selected server.")] string? server, [Description("KeepLastState, ClearOnStartup, or RestoreSnapshot.")] string mode, [Description("When true, validates the operation without changing state.")] bool dryRun, CancellationToken cancellationToken) => facade.SetStartupMemoryModeAsync(server, mode, dryRun, cancellationToken);

    [McpServerTool(Name = "modbuslab_validate_memory_write", Title = "Validate memory write", ReadOnly = true), Description("Validates a memory write payload without changing state.")]
    public Task<string> ValidateMemoryWrite([Description("Server id or name. Empty uses selected server.")] string? server, [Description("Memory area.")] string area, [Description("Zero-based start address.")] int start, [Description("JSON array of values.")] string valuesJson, CancellationToken cancellationToken) => facade.ValidateMemoryWriteAsync(server, area, start, valuesJson, cancellationToken);

    [McpServerTool(Name = "modbuslab_validate_watch_write", Title = "Validate watch write", ReadOnly = true), Description("Validates a typed watch write without changing state.")]
    public Task<string> ValidateWatchWrite([Description("Server id or name. Empty uses selected server.")] string? server, [Description("Watch name.")] string watchName, [Description("Formatted value.")] string value, CancellationToken cancellationToken) => facade.ValidateWatchWriteAsync(server, watchName, value, cancellationToken);

    [McpServerTool(Name = "modbuslab_validate_rule_payload", Title = "Validate rule payload", ReadOnly = true), Description("Validates a simulation, fault, or reaction JSON payload.")]
    public Task<string> ValidateRulePayload([Description("simulation, fault, or reaction.")] string ruleKind, [Description("Rule JSON payload.")] string payloadJson, CancellationToken cancellationToken) => facade.ValidateRulePayloadAsync(ruleKind, payloadJson, cancellationToken);
}
