using ModbusLab.Models;
using ModbusLab.Runtime;
using ModbusLab.ViewModels;
using ModbusLab.Validation;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace ModbusLab.Mcp;

public sealed class ModbusLabMcpFacade(MainWindowViewModel viewModel, Dispatcher dispatcher) : IModbusLabMcpFacade
{
    private readonly MainWindowViewModel _viewModel = viewModel;
    private readonly Dispatcher _dispatcher = dispatcher;
    private Func<object>? _mcpHostStatusFactory;
    private Func<Task>? _restartMcpHostAsync;

    public void ConfigureMcpHost(Func<object> statusFactory, Func<Task> restartMcpHostAsync)
    {
        _mcpHostStatusFactory = statusFactory;
        _restartMcpHostAsync = restartMcpHostAsync;
    }

    public Task<string> GetProjectSummaryAsync(CancellationToken cancellationToken) =>
        RunRead("project_summary", () => new
        {
            projectPath = ProjectStore.CurrentPath,
            serverCount = _viewModel.Project.Servers.Count,
            selectedServerId = _viewModel.SelectedRuntime?.Profile.Id,
            selectedServerName = _viewModel.SelectedRuntime?.Profile.Name,
            mcp = new
            {
                _viewModel.Project.Mcp.Enabled,
                _viewModel.Project.Mcp.Port,
                endpoint = $"http://127.0.0.1:{_viewModel.Project.Mcp.Port}/mcp",
                _viewModel.Project.Mcp.RequireToken,
                _viewModel.Project.Mcp.AllowMutations
            },
            host = _mcpHostStatusFactory?.Invoke(),
            projectWarnings = _viewModel.ProjectWarnings,
            lastSaveError = _viewModel.LastSaveError,
            diagnostics = McpDiagnosticLog.Snapshot().Take(25)
        }, cancellationToken);

    public Task<string> ListServersAsync(CancellationToken cancellationToken) =>
        RunRead("list_servers", () => _viewModel.Runtimes.Values
            .OrderBy(x => x.Profile.Name)
            .Select(x => new
            {
                x.Profile.Id,
                x.Profile.Name,
                x.Profile.Endpoint,
                x.Profile.UnitId,
                x.Server.IsRunning,
                simulationRunning = x.Simulator.IsRunning,
                simulationRequested = x.SimulationRequested,
                watches = x.Profile.WatchItems.Count,
                simulationRules = x.Profile.SimulationRules.Count,
                faultRules = x.Profile.FaultRules.Count,
                reactions = x.Profile.WriteReactionRules.Count
            }), cancellationToken);

    public Task<string> GetSelectedServerAsync(CancellationToken cancellationToken) =>
        RunRead("selected_server", () => _viewModel.SelectedRuntime is { } runtime ? ServerSummary(runtime) : null, cancellationToken);

    public Task<string> GetServerSettingsAsync(string? server, CancellationToken cancellationToken) =>
        RunRead("server_settings", () =>
        {
            var runtime = ResolveRuntime(server);
            return new
            {
                runtime.Profile.Id,
                runtime.Profile.Name,
                runtime.Profile.BindAddress,
                runtime.Profile.Port,
                runtime.Profile.UnitId,
                runtime.Profile.ByteOrder,
                runtime.Profile.WordOrder,
                runtime.Profile.WriteMode,
                runtime.Profile.ReactionTriggerScope,
                runtime.Profile.StartupMemoryMode,
                runtime.Profile.ResponseDelayMs,
                runtime.Profile.MaxRequestsPerSecond,
                memorySizes = new
                {
                    coils = runtime.Store.GetSize(MemoryArea.Coils),
                    discreteInputs = runtime.Store.GetSize(MemoryArea.DiscreteInputs),
                    holdingRegisters = runtime.Store.GetSize(MemoryArea.HoldingRegisters),
                    inputRegisters = runtime.Store.GetSize(MemoryArea.InputRegisters)
                },
                runtime.Server.IsRunning,
                simulationRunning = runtime.Simulator.IsRunning
            };
        }, cancellationToken);

    public Task<string> GetMcpStatusAsync(CancellationToken cancellationToken) =>
        RunRead("mcp_status", () => new
        {
            settings = new
            {
                _viewModel.Project.Mcp.Enabled,
                _viewModel.Project.Mcp.Port,
                endpoint = $"http://127.0.0.1:{_viewModel.Project.Mcp.Port}/mcp",
                _viewModel.Project.Mcp.RequireToken,
                _viewModel.Project.Mcp.AllowMutations,
                tokenConfigured = !string.IsNullOrWhiteSpace(_viewModel.Project.Mcp.AccessToken)
            },
            host = _mcpHostStatusFactory?.Invoke(),
            diagnostics = McpDiagnosticLog.Snapshot().Take(100)
        }, cancellationToken);

    public Task<string> GetMemorySliceAsync(string? server, string area, int start, int count, CancellationToken cancellationToken) =>
        RunRead("memory_slice", () =>
        {
            var runtime = ResolveRuntime(server);
            var memoryArea = ParseArea(area);
            count = Math.Clamp(count, 1, 500);
            var size = runtime.Store.GetSize(memoryArea);
            if (start < 0 || start + count > size)
            {
                throw new ArgumentOutOfRangeException(nameof(start), "The requested memory slice is outside the area range.");
            }

            object values = IsBitArea(memoryArea)
                ? runtime.Store.ReadBits(memoryArea, start, count, markAccess: false)
                : runtime.Store.ReadRegisters(memoryArea, start, count, markAccess: false);
            return new { server = runtime.Profile.Name, area = memoryArea, start, count, values };
        }, cancellationToken);

    public Task<string> GetWatchesAsync(string? server, CancellationToken cancellationToken) =>
        RunRead("watches", () =>
        {
            var runtime = ResolveRuntime(server);
            MainWindowViewModel.RefreshWatchValues(runtime);
            return runtime.Profile.WatchItems.Select(x => new
            {
                x.Enabled,
                x.Name,
                x.Area,
                x.Address,
                x.DataType,
                x.Count,
                x.StringFormat,
                value = x.DisplayValue
            });
        }, cancellationToken);

    public Task<string> GetAutomationRulesAsync(string? server, CancellationToken cancellationToken) =>
        RunRead("automation_rules", () =>
        {
            var runtime = ResolveRuntime(server);
            return new
            {
                simulation = runtime.Profile.SimulationRules,
                faults = runtime.Profile.FaultRules,
                reactions = runtime.Profile.WriteReactionRules
            };
        }, cancellationToken);

    public Task<string> GetRuntimeDiagnosticsAsync(string? server, CancellationToken cancellationToken) =>
        RunRead("runtime_diagnostics", () =>
        {
            var runtime = ResolveRuntime(server);
            var metrics = runtime.Server.GetMetricsSnapshot();
            return new
            {
                server = ServerSummary(runtime),
                metrics,
                clients = runtime.Server.GetClientsSnapshot(),
                blocks = runtime.Server.GetBlocksSnapshot().Take(500),
                logs = runtime.Server.GetLogsSnapshot().Take(500),
                projectWarnings = _viewModel.ProjectWarnings,
                lastSaveError = _viewModel.LastSaveError,
                mcp = McpDiagnosticLog.Snapshot().Take(100)
            };
        }, cancellationToken);

    public Task<string> SelectServerAsync(string server, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("select_server", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            if (!dryRun)
            {
                _viewModel.SelectedRuntime = runtime;
                _viewModel.RefreshInstanceList(runtime.Profile.Id);
            }

            return new { selected = ServerSummary(runtime), dryRun };
        }, cancellationToken);

    public Task<string> CreateServerAsync(string? name, string? bindAddress, int port, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("create_server", dryRun, () =>
        {
            var serverName = NextUniqueServerName(string.IsNullOrWhiteSpace(name) ? $"Server {_viewModel.Project.Servers.Count + 1}" : name.Trim());
            var serverBindAddress = string.IsNullOrWhiteSpace(bindAddress) ? "0.0.0.0" : bindAddress.Trim();
            var serverPort = port == 0 ? _viewModel.NextAvailablePort() : port;
            var profile = ServerProfile.CreateDefault(serverName, serverBindAddress, serverPort);
            DomainValidator.ThrowIfInvalid(DomainValidator.ValidateServerSettings(profile));
            if (!dryRun)
            {
                _viewModel.Project.Servers.Add(profile);
                var runtime = new ServerRuntime(profile);
                _viewModel.Runtimes[profile.Id] = runtime;
                _viewModel.SelectedRuntime = runtime;
                _viewModel.RefreshInstanceList(profile.Id);
                _viewModel.SaveNow();
                return new { server = ServerSummary(runtime), dryRun };
            }

            return new { server = new { profile.Id, profile.Name, profile.Endpoint }, dryRun };
        }, cancellationToken);

    public Task<string> CloneServerAsync(string server, string? name, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("clone_server", dryRun, () =>
        {
            var source = ResolveRuntime(server);
            var cloneName = NextUniqueServerName(string.IsNullOrWhiteSpace(name) ? $"{source.Profile.Name} copy" : name.Trim());
            var clone = source.Profile.CloneAs(cloneName, _viewModel.NextAvailablePort());
            DomainValidator.ThrowIfInvalid(new ValidationResult<ServerProfile>(clone, DomainValidator.ValidateProject(
                new ProjectModel { Servers = [clone] })));
            if (!dryRun)
            {
                _viewModel.Project.Servers.Add(clone);
                var runtime = new ServerRuntime(clone);
                _viewModel.Runtimes[clone.Id] = runtime;
                _viewModel.SelectedRuntime = runtime;
                _viewModel.RefreshInstanceList(clone.Id);
                _viewModel.SaveNow();
                return new { source = source.Profile.Name, server = ServerSummary(runtime), dryRun };
            }

            return new { source = source.Profile.Name, server = new { clone.Id, clone.Name, clone.Endpoint }, dryRun };
        }, cancellationToken);

    public Task<string> DeleteServerAsync(string server, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("delete_server", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var deleted = ServerSummary(runtime);
            if (!dryRun)
            {
                runtime.Server.Stop();
                runtime.Simulator.Stop();
                _viewModel.Project.Servers.Remove(runtime.Profile);
                _viewModel.Runtimes.Remove(runtime.Profile.Id);

                if (_viewModel.Project.Servers.Count == 0)
                {
                    var profile = ServerProfile.CreateDefault("Server 1", "0.0.0.0", _viewModel.NextAvailablePort());
                    _viewModel.Project.Servers.Add(profile);
                    var replacement = new ServerRuntime(profile);
                    _viewModel.Runtimes[profile.Id] = replacement;
                    _viewModel.SelectedRuntime = replacement;
                    _viewModel.RefreshInstanceList(profile.Id);
                }
                else
                {
                    var next = _viewModel.Runtimes.Values.OrderBy(x => x.Profile.Name).FirstOrDefault();
                    _viewModel.SelectedRuntime = next;
                    _viewModel.RefreshInstanceList(next?.Profile.Id);
                }

                _viewModel.SaveNow();
            }

            return new { deleted, dryRun };
        }, cancellationToken);

    public Task<string> UpdateServerSettingsAsync(string? server, string settingsJson, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("update_server_settings", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var update = Deserialize<ServerSettingsUpdate>(settingsJson, "server settings update");
            if (runtime.Server.IsRunning && !dryRun)
            {
                throw new InvalidOperationException("Stop the server before changing server settings.");
            }

            var preview = ApplyServerSettings(runtime.Profile, update, apply: !dryRun);
            if (!dryRun)
            {
                _viewModel.RefreshInstanceList(runtime.Profile.Id);
                _viewModel.SaveNow();
            }

            return new { server = runtime.Profile.Name, settings = preview, dryRun };
        }, cancellationToken);

    public Task<string> UpdateMcpSettingsAsync(string settingsJson, bool restartHost, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("update_mcp_settings", dryRun, () =>
        {
            var update = Deserialize<McpSettingsUpdate>(settingsJson, "MCP settings update");
            var current = _viewModel.Project.Mcp;
            var next = new McpSettings
            {
                Enabled = update.Enabled ?? current.Enabled,
                Port = update.Port ?? current.Port,
                AccessToken = update.RegenerateToken == true
                    ? McpSettings.GenerateAccessToken()
                    : string.IsNullOrWhiteSpace(update.AccessToken) ? current.AccessToken : update.AccessToken,
                RequireToken = update.RequireToken ?? current.RequireToken,
                AllowMutations = update.AllowMutations ?? current.AllowMutations
            };
            DomainValidator.ThrowIfInvalid(DomainValidator.ValidateMcpSettings(next));

            if (!dryRun)
            {
                _viewModel.Project.Mcp = next;
                _viewModel.SaveNow();
                if (restartHost && _restartMcpHostAsync is not null)
                {
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(250).ConfigureAwait(false);
                        await _restartMcpHostAsync().ConfigureAwait(false);
                    });
                }
            }

            return new
            {
                next.Enabled,
                next.Port,
                endpoint = $"http://127.0.0.1:{next.Port}/mcp",
                next.RequireToken,
                next.AllowMutations,
                tokenConfigured = !string.IsNullOrWhiteSpace(next.AccessToken),
                restartScheduled = restartHost && !dryRun && _restartMcpHostAsync is not null,
                dryRun
            };
        }, cancellationToken);

    public Task<string> StartServerAsync(string? server, bool dryRun, CancellationToken cancellationToken) =>
        RunMutationAsync("start_server", dryRun, async () =>
        {
            var runtime = ResolveRuntime(server);
            if (dryRun)
            {
                return new { server = runtime.Profile.Name, wouldStart = !runtime.Server.IsRunning, dryRun };
            }

            var error = await _viewModel.StartRuntimeAsync(runtime);
            if (!string.IsNullOrWhiteSpace(error))
            {
                throw new InvalidOperationException(error);
            }

            _viewModel.RefreshInstanceList(runtime.Profile.Id);
            return new { server = runtime.Profile.Name, runtime.Server.IsRunning };
        }, cancellationToken);

    public Task<string> StopServerAsync(string? server, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("stop_server", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            if (!dryRun)
            {
                _viewModel.StopRuntime(runtime);
            }

            return new { server = runtime.Profile.Name, wouldStop = runtime.Server.IsRunning || dryRun, dryRun };
        }, cancellationToken);

    public Task<string> StartAllServersAsync(bool dryRun, CancellationToken cancellationToken) =>
        RunMutationAsync("start_all_servers", dryRun, async () =>
        {
            if (dryRun)
            {
                return new { count = _viewModel.Runtimes.Values.Count(x => !x.Server.IsRunning), dryRun };
            }

            var errors = await _viewModel.StartAllAsync();
            return new { started = _viewModel.Runtimes.Values.Count(x => x.Server.IsRunning), errors };
        }, cancellationToken);

    public Task<string> StopAllServersAsync(bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("stop_all_servers", dryRun, () =>
        {
            var count = _viewModel.Runtimes.Values.Count(x => x.Server.IsRunning);
            if (!dryRun)
            {
                _viewModel.StopAll();
            }

            return new { stopped = count, dryRun };
        }, cancellationToken);

    public Task<string> SetSimulationAsync(string? server, bool running, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("set_simulation", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            if (!dryRun)
            {
                _viewModel.SetSimulationRequested(runtime, running);
            }

            return new
            {
                server = runtime.Profile.Name,
                simulationRequested = running,
                simulationRunning = !dryRun && runtime.Simulator.IsRunning,
                dryRun
            };
        }, cancellationToken);

    public Task<string> WriteMemoryAsync(string? server, string area, int start, string valuesJson, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("write_memory", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var memoryArea = ParseArea(area);
            if (IsBitArea(memoryArea))
            {
                var values = ParseBoolArray(valuesJson);
                ValidateRange(runtime, memoryArea, start, values.Length);
                if (!dryRun)
                {
                    runtime.Store.WriteBits(memoryArea, start, values, markAccess: false);
                    runtime.Server.ApplyLocalWriteReactions(memoryArea, start, values.Length);
                    _viewModel.SaveNow(createBackup: false);
                }

                return new { server = runtime.Profile.Name, area = memoryArea, start, count = values.Length, values, dryRun };
            }
            else
            {
                var values = ParseUShortArray(valuesJson);
                ValidateRange(runtime, memoryArea, start, values.Length);
                if (!dryRun)
                {
                    runtime.Store.WriteRegisters(memoryArea, start, values, markAccess: false);
                    runtime.Server.ApplyLocalWriteReactions(memoryArea, start, values.Length);
                    _viewModel.SaveNow(createBackup: false);
                }

                return new { server = runtime.Profile.Name, area = memoryArea, start, count = values.Length, values, dryRun };
            }
        }, cancellationToken);

    public Task<string> ClearMemoryAsync(string? server, string area, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("clear_memory", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var memoryArea = ParseArea(area);
            if (!dryRun)
            {
                runtime.Store.ClearArea(memoryArea, markAccess: false);
                runtime.Server.ApplyLocalWriteReactions(memoryArea, 0, runtime.Store.GetSize(memoryArea));
                _viewModel.SaveNow();
            }

            return new { server = runtime.Profile.Name, area = memoryArea, cleared = runtime.Store.GetSize(memoryArea), dryRun };
        }, cancellationToken);

    public Task<string> CaptureStartupSnapshotAsync(string? server, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("capture_startup_snapshot", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            if (!dryRun)
            {
                runtime.Profile.StartupSnapshot = runtime.Store.CreateMemorySnapshot();
                runtime.Profile.StartupMemoryMode = StartupMemoryMode.RestoreSnapshot;
                _viewModel.SaveNow();
            }

            return new { server = runtime.Profile.Name, mode = StartupMemoryMode.RestoreSnapshot, dryRun };
        }, cancellationToken);

    public Task<string> WriteWatchAsync(string? server, string watchName, string value, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("write_watch", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var watch = ResolveWatch(runtime, watchName);
            var watchValidation = DomainValidator.ValidateWatch(watch, runtime.Profile.WatchItems, watch);
            DomainValidator.ThrowIfInvalid(watchValidation);
            DomainValidator.ThrowIfInvalid(DomainValidator.ValidateWatchValue(
                watchValidation.NormalizedValue,
                value,
                runtime.Profile.ByteOrder,
                runtime.Profile.WordOrder));
            if (!dryRun)
            {
                _viewModel.WriteWatchValue(runtime, watch, value);
            }

            return new { server = runtime.Profile.Name, watch = watch.Name, value, dryRun };
        }, cancellationToken);

    public Task<string> UpsertWatchAsync(string? server, string watchJson, string? existingName, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("upsert_watch", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var watch = Deserialize<WatchItem>(watchJson, "watch");
            var existing = string.IsNullOrWhiteSpace(existingName) ? null : ResolveWatch(runtime, existingName);
            var validation = DomainValidator.ValidateWatch(watch, runtime.Profile.WatchItems, existing);
            DomainValidator.ThrowIfInvalid(validation);
            watch = validation.NormalizedValue;
            if (!dryRun)
            {
                if (existing is null)
                {
                    runtime.Profile.WatchItems.Add(watch);
                }
                else
                {
                    CopyWatch(watch, existing);
                }

                _viewModel.SaveNow();
            }

            return new { server = runtime.Profile.Name, watch = watch.Name, action = string.IsNullOrWhiteSpace(existingName) ? "add" : "upsert", dryRun };
        }, cancellationToken);

    public Task<string> DeleteWatchAsync(string? server, string watchName, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("delete_watch", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var watch = ResolveWatch(runtime, watchName);
            if (!dryRun)
            {
                runtime.Profile.WatchItems.Remove(watch);
                _viewModel.SaveNow();
            }

            return new { server = runtime.Profile.Name, deleted = watch.Name, dryRun };
        }, cancellationToken);

    public Task<string> UpsertSimulationRuleAsync(string? server, string ruleJson, int index, bool dryRun, CancellationToken cancellationToken) =>
        UpsertRule("upsert_simulation_rule", server, ruleJson, index, dryRun, p => p.SimulationRules, cancellationToken);

    public Task<string> DeleteSimulationRuleAsync(string? server, int index, bool dryRun, CancellationToken cancellationToken) =>
        DeleteRule("delete_simulation_rule", server, index, dryRun, p => p.SimulationRules, cancellationToken);

    public Task<string> UpsertFaultRuleAsync(string? server, string ruleJson, int index, bool dryRun, CancellationToken cancellationToken) =>
        UpsertRule("upsert_fault_rule", server, ruleJson, index, dryRun, p => p.FaultRules, cancellationToken);

    public Task<string> DeleteFaultRuleAsync(string? server, int index, bool dryRun, CancellationToken cancellationToken) =>
        DeleteRule("delete_fault_rule", server, index, dryRun, p => p.FaultRules, cancellationToken);

    public Task<string> UpsertReactionAsync(string? server, string reactionJson, int index, bool dryRun, CancellationToken cancellationToken) =>
        UpsertRule("upsert_reaction", server, reactionJson, index, dryRun, p => p.WriteReactionRules, cancellationToken);

    public Task<string> DeleteReactionAsync(string? server, int index, bool dryRun, CancellationToken cancellationToken) =>
        DeleteRule("delete_reaction", server, index, dryRun, p => p.WriteReactionRules, cancellationToken);

    public Task<string> ResetStatsAsync(string? server, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("reset_stats", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            if (!dryRun)
            {
                runtime.Server.ResetStats();
            }

            return new { server = runtime.Profile.Name, reset = true, dryRun };
        }, cancellationToken);

    public Task<string> ClearLogsAsync(string? server, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("clear_logs", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var count = runtime.Server.GetLogsSnapshot().Count;
            if (!dryRun)
            {
                runtime.Server.ClearLogs();
            }

            return new { server = runtime.Profile.Name, cleared = count, dryRun };
        }, cancellationToken);

    public Task<string> ClearLogEntriesAsync(string? server, string keysJson, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("clear_log_entries", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var keys = ParseStringArray(keysJson).ToHashSet(StringComparer.Ordinal);
            var count = runtime.Server.GetLogsSnapshot().Count(x => keys.Contains(x.Key));
            if (!dryRun)
            {
                runtime.Server.ClearLogs(keys);
            }

            return new { server = runtime.Profile.Name, requested = keys.Count, cleared = count, dryRun };
        }, cancellationToken);

    public Task<string> ClearBlocksAsync(string? server, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("clear_blocks", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var count = runtime.Server.GetBlocksSnapshot().Count;
            if (!dryRun)
            {
                runtime.Server.ClearBlocks();
            }

            return new { server = runtime.Profile.Name, cleared = count, dryRun };
        }, cancellationToken);

    public Task<string> ClearBlockEntriesAsync(string? server, string keysJson, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("clear_block_entries", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var keys = ParseStringArray(keysJson).ToHashSet(StringComparer.Ordinal);
            var count = runtime.Server.GetBlocksSnapshot().Count(x => keys.Contains(x.Key));
            if (!dryRun)
            {
                runtime.Server.ClearBlocks(keys);
            }

            return new { server = runtime.Profile.Name, requested = keys.Count, cleared = count, dryRun };
        }, cancellationToken);

    public Task<string> ClearInactiveClientsAsync(string? server, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("clear_inactive_clients", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var count = runtime.Server.GetClientsSnapshot().Count(x => !x.Active);
            if (!dryRun)
            {
                runtime.Server.ClearInactiveClients();
            }

            return new { server = runtime.Profile.Name, cleared = count, dryRun };
        }, cancellationToken);

    public Task<string> DisconnectClientAsync(string? server, string clientKey, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("disconnect_client", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var client = runtime.Server.GetClientsSnapshot().FirstOrDefault(x => string.Equals(x.Key, clientKey, StringComparison.Ordinal));
            if (client is null)
            {
                throw new InvalidOperationException($"Client '{clientKey}' was not found.");
            }

            if (!dryRun && client.Active)
            {
                runtime.Server.DisconnectClient(client.Key);
            }

            return new { server = runtime.Profile.Name, client = client.Key, client.Active, disconnected = client.Active, dryRun };
        }, cancellationToken);

    public Task<string> ExportServerAsync(string? server, string path, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("export_server", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            if (!dryRun)
            {
                ServerProfileTransfer.Export(runtime.Profile, path);
            }

            return new { server = runtime.Profile.Name, path = Path.GetFullPath(path), dryRun };
        }, cancellationToken);

    public Task<string> ImportServerAsync(string path, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("import_server", dryRun, () =>
        {
            var profile = ServerProfileTransfer.Import(path);
            var preview = _viewModel.PrepareImportedServer(profile);
            if (dryRun)
            {
                return new { source = Path.GetFullPath(path), importedName = preview.Name, dryRun };
            }

            var runtime = _viewModel.ImportServer(profile);
            return new { source = Path.GetFullPath(path), server = ServerSummary(runtime), dryRun };
        }, cancellationToken);

    public Task<string> ResetRuleHitsAsync(string? server, string ruleKind, int index, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("reset_rule_hits", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var kind = ruleKind.Trim().ToLowerInvariant();
            var count = kind switch
            {
                "simulation" or "simulationrule" => ResetRuntimeState(runtime.Profile.SimulationRules, index, ResetSimulationRuntimeState, !dryRun),
                "fault" or "faultrule" => ResetRuntimeState(runtime.Profile.FaultRules, index, ResetFaultRuntimeState, !dryRun),
                "reaction" or "writereaction" or "writereactionrule" => ResetRuntimeState(runtime.Profile.WriteReactionRules, index, ResetReactionRuntimeState, !dryRun),
                _ => throw new ArgumentException("ruleKind must be simulation, fault, or reaction.")
            };

            if (!dryRun)
            {
                _viewModel.SaveNow(createBackup: false);
            }

            return new { server = runtime.Profile.Name, ruleKind = kind, index, reset = count, dryRun };
        }, cancellationToken);

    public Task<string> SetStartupMemoryModeAsync(string? server, string mode, bool dryRun, CancellationToken cancellationToken) =>
        RunMutation("set_startup_memory_mode", dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            if (!Enum.TryParse<StartupMemoryMode>(mode, ignoreCase: true, out var startupMode) || !Enum.IsDefined(startupMode))
            {
                throw new ArgumentException("mode must be KeepLastState, ClearOnStartup, or RestoreSnapshot.");
            }

            if (startupMode == StartupMemoryMode.RestoreSnapshot && runtime.Profile.StartupSnapshot is null)
            {
                throw new InvalidOperationException("Cannot use RestoreSnapshot because this server has no startup snapshot.");
            }

            if (!dryRun)
            {
                runtime.Profile.StartupMemoryMode = startupMode;
                _viewModel.SaveNow();
            }

            return new { server = runtime.Profile.Name, mode = startupMode, dryRun };
        }, cancellationToken);

    public Task<string> ValidateMemoryWriteAsync(string? server, string area, int start, string valuesJson, CancellationToken cancellationToken) =>
        RunRead("validate_memory_write", () =>
        {
            try
            {
                var runtime = ResolveRuntime(server);
                var memoryArea = ParseArea(area);
                Array values = IsBitArea(memoryArea) ? ParseBoolArray(valuesJson) : ParseUShortArray(valuesJson);
                ValidateRange(runtime, memoryArea, start, values.Length);
                return ValidationResponse(values);
            }
            catch (Exception ex) when (ex is JsonException or FormatException or OverflowException or ArgumentException)
            {
                return InvalidValidationResponse(ex.Message);
            }
        }, cancellationToken);

    public Task<string> ValidateWatchWriteAsync(string? server, string watchName, string value, CancellationToken cancellationToken) =>
        RunRead("validate_watch_write", () =>
        {
            try
            {
                var runtime = ResolveRuntime(server);
                var watch = ResolveWatch(runtime, watchName);
                var result = DomainValidator.ValidateWatchValue(watch, value, runtime.Profile.ByteOrder, runtime.Profile.WordOrder);
                return ValidationResponse(result);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                return InvalidValidationResponse(ex.Message);
            }
        }, cancellationToken);

    public Task<string> ValidateRulePayloadAsync(string ruleKind, string payloadJson, CancellationToken cancellationToken) =>
        RunRead("validate_rule_payload", () =>
        {
            var normalized = ruleKind.Trim().ToLowerInvariant();
            try
            {
                var runtime = _viewModel.SelectedRuntime;
                return normalized switch
                {
                    "simulation" or "simulationrule" => ValidationResponse(
                        DomainValidator.ValidateSimulationRule(
                            Deserialize<SimulationRule>(payloadJson, "simulation rule"),
                            runtime?.Profile.WatchItems)),
                    "fault" or "faultrule" => ValidationResponse(
                        DomainValidator.ValidateFaultRule(Deserialize<FaultRule>(payloadJson, "fault rule"))),
                    "reaction" or "writereaction" or "writereactionrule" => ValidationResponse(
                        DomainValidator.ValidateReaction(
                            Deserialize<WriteReactionRule>(payloadJson, "write reaction"),
                            runtime?.Profile.WatchItems)),
                    _ => InvalidValidationResponse("ruleKind must be simulation, fault, or reaction.", nameof(ruleKind))
                };
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException)
            {
                return InvalidValidationResponse(ex.Message);
            }
        }, cancellationToken);

    private Task<string> UpsertRule<T>(
        string operation,
        string? server,
        string payloadJson,
        int index,
        bool dryRun,
        Func<ServerProfile, List<T>> selector,
        CancellationToken cancellationToken)
    {
        return RunMutation(operation, dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var rule = Deserialize<T>(payloadJson, typeof(T).Name);
            var validation = ValidateRule(runtime, rule);
            DomainValidator.ThrowIfInvalid(validation);
            rule = validation.NormalizedValue;
            var list = selector(runtime.Profile);
            var action = index < 0 ? "add" : "update";
            if (index >= list.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), "Rule index is outside the current list.");
            }

            if (!dryRun)
            {
                if (index < 0)
                {
                    list.Add(rule);
                    index = list.Count - 1;
                }
                else
                {
                    list[index] = rule;
                }

                _viewModel.SaveNow();
            }

            return new { server = runtime.Profile.Name, action, index, rule, dryRun };
        }, cancellationToken);
    }

    private Task<string> DeleteRule<T>(
        string operation,
        string? server,
        int index,
        bool dryRun,
        Func<ServerProfile, List<T>> selector,
        CancellationToken cancellationToken)
    {
        return RunMutation(operation, dryRun, () =>
        {
            var runtime = ResolveRuntime(server);
            var list = selector(runtime.Profile);
            if (index < 0 || index >= list.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), "Rule index is outside the current list.");
            }

            var removed = list[index];
            if (!dryRun)
            {
                list.RemoveAt(index);
                _viewModel.SaveNow();
            }

            return new { server = runtime.Profile.Name, index, removed, dryRun };
        }, cancellationToken);
    }

    private async Task<string> RunRead(string operation, Func<object?> action, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _dispatcher.InvokeAsync(() => action(), DispatcherPriority.Normal, cancellationToken);
            McpDiagnosticLog.Add(operation, true, "OK");
            return Json(new { ok = true, result });
        }
        catch (Exception ex)
        {
            McpDiagnosticLog.Add(operation, false, ex.Message);
            return Json(new { ok = false, error = ex.Message });
        }
    }

    private async Task<string> RunMutation(string operation, bool dryRun, Func<object?> action, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _dispatcher.InvokeAsync(() =>
            {
                if (!dryRun && !_viewModel.Project.Mcp.AllowMutations)
                {
                    throw new InvalidOperationException("MCP mutations are disabled in application settings.");
                }

                return action();
            }, DispatcherPriority.Normal, cancellationToken);
            McpDiagnosticLog.Add(operation, true, dryRun ? "Dry-run OK" : "OK");
            return Json(new { ok = true, dryRun, result });
        }
        catch (Exception ex)
        {
            McpDiagnosticLog.Add(operation, false, ex.Message);
            return Json(new { ok = false, dryRun, error = ex.Message });
        }
    }

    private async Task<string> RunMutationAsync(string operation, bool dryRun, Func<Task<object?>> action, CancellationToken cancellationToken)
    {
        try
        {
            var nested = await _dispatcher.InvokeAsync(() =>
            {
                if (!dryRun && !_viewModel.Project.Mcp.AllowMutations)
                {
                    throw new InvalidOperationException("MCP mutations are disabled in application settings.");
                }

                return action();
            }, DispatcherPriority.Normal, cancellationToken);
            var result = await nested;
            McpDiagnosticLog.Add(operation, true, dryRun ? "Dry-run OK" : "OK");
            return Json(new { ok = true, dryRun, result });
        }
        catch (Exception ex)
        {
            McpDiagnosticLog.Add(operation, false, ex.Message);
            return Json(new { ok = false, dryRun, error = ex.Message });
        }
    }

    private ServerRuntime ResolveRuntime(string? server)
    {
        if (string.IsNullOrWhiteSpace(server))
        {
            return _viewModel.SelectedRuntime ?? _viewModel.Runtimes.Values.OrderBy(x => x.Profile.Name).FirstOrDefault()
                ?? throw new InvalidOperationException("No server is available.");
        }

        if (Guid.TryParse(server, out var id) && _viewModel.Runtimes.TryGetValue(id, out var byId))
        {
            return byId;
        }

        return _viewModel.Runtimes.Values.FirstOrDefault(x => string.Equals(x.Profile.Name, server, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Server '{server}' was not found.");
    }

    private static WatchItem ResolveWatch(ServerRuntime runtime, string watchName)
    {
        var matches = runtime.Profile.WatchItems
            .Where(x => string.Equals(x.Name, watchName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new InvalidOperationException($"Watch '{watchName}' was not found."),
            _ => throw new InvalidOperationException($"Watch '{watchName}' is ambiguous because the name is duplicated.")
        };
    }

    private string NextUniqueServerName(string baseName)
    {
        var used = _viewModel.Project.Servers.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(baseName))
        {
            return baseName;
        }

        for (var index = 2; ; index++)
        {
            var candidate = $"{baseName} {index}";
            if (!used.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private static void CopyWatch(WatchItem source, WatchItem target)
    {
        target.Enabled = source.Enabled;
        target.Name = source.Name;
        target.Area = source.Area;
        target.Address = source.Address;
        target.DataType = source.DataType;
        target.Count = source.Count;
        target.StringFormat = source.StringFormat;
    }

    private static ValidationResult<T> ValidateRule<T>(ServerRuntime runtime, T rule)
    {
        if (rule is SimulationRule simulationRule)
        {
            var result = DomainValidator.ValidateSimulationRule(simulationRule, runtime.Profile.WatchItems);
            return new ValidationResult<T>((T)(object)result.NormalizedValue, result.Issues);
        }

        if (rule is FaultRule faultRule)
        {
            var result = DomainValidator.ValidateFaultRule(faultRule);
            return new ValidationResult<T>((T)(object)result.NormalizedValue, result.Issues);
        }

        if (rule is WriteReactionRule reactionRule)
        {
            var result = DomainValidator.ValidateReaction(reactionRule, runtime.Profile.WatchItems);
            return new ValidationResult<T>((T)(object)result.NormalizedValue, result.Issues);
        }

        return new ValidationResult<T>(rule, []);
    }

    private static object ValidationResponse<T>(ValidationResult<T> result) => new
    {
        valid = result.IsValid,
        normalized = result.NormalizedValue,
        errors = result.Issues
    };

    private static object ValidationResponse(object normalized) => new
    {
        valid = true,
        normalized,
        errors = Array.Empty<ValidationIssue>()
    };

    private static object InvalidValidationResponse(string message, string field = "$") => new
    {
        valid = false,
        normalized = (object?)null,
        errors = new[] { new ValidationIssue(field, message) }
    };

    private static MemoryArea ParseArea(string area) =>
        Enum.TryParse<MemoryArea>(area, ignoreCase: true, out var result) && Enum.IsDefined(result)
            ? result
            : throw new ArgumentException($"Unknown memory area '{area}'.");

    private static bool IsBitArea(MemoryArea area) => area is MemoryArea.Coils or MemoryArea.DiscreteInputs;

    private static bool[] ParseBoolArray(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("valuesJson must be a JSON array.");
        }

        return [.. document.RootElement.EnumerateArray().Select(x => x.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => x.GetInt32() != 0,
            JsonValueKind.String => x.GetString()?.Equals("true", StringComparison.OrdinalIgnoreCase) == true || x.GetString() == "1",
            _ => throw new FormatException("Bit values must be booleans, 0/1 numbers, or true/false strings.")
        })];
    }

    private static ushort[] ParseUShortArray(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("valuesJson must be a JSON array.");
        }

        return [.. document.RootElement.EnumerateArray().Select(x => x.ValueKind switch
        {
            JsonValueKind.Number => x.GetUInt16(),
            JsonValueKind.String => ParseRegisterString(x.GetString() ?? ""),
            _ => throw new FormatException("Register values must be numbers or strings.")
        })];
    }

    private static string[] ParseStringArray(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("JSON payload must be a string array.");
        }

        return [.. document.RootElement.EnumerateArray().Select(x =>
            x.ValueKind == JsonValueKind.String
                ? x.GetString() ?? ""
                : throw new FormatException("All array items must be strings.")).Where(x => !string.IsNullOrWhiteSpace(x))];
    }

    private static ushort ParseRegisterString(string value)
    {
        var trimmed = value.Trim();
        return trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ushort.Parse(trimmed[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
            : ushort.Parse(trimmed, CultureInfo.InvariantCulture);
    }

    private static void ValidateRange(ServerRuntime runtime, MemoryArea area, int start, int count)
    {
        var size = runtime.Store.GetSize(area);
        if (start < 0 || count < 1 || start + count > size)
        {
            throw new ArgumentOutOfRangeException(nameof(start), "The write range is outside the memory area.");
        }
    }

    private static T Deserialize<T>(string json, string label)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, ProjectStore.JsonOptions)
                ?? throw new InvalidDataException($"The {label} payload is empty.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"The {label} payload is not valid JSON.", ex);
        }
    }

    private static object ServerSummary(ServerRuntime runtime) => new
    {
        runtime.Profile.Id,
        runtime.Profile.Name,
        runtime.Profile.Endpoint,
        runtime.Server.IsRunning,
        simulationRunning = runtime.Simulator.IsRunning,
        simulationRequested = runtime.SimulationRequested
    };

    private static object ApplyServerSettings(ServerProfile profile, ServerSettingsUpdate update, bool apply)
    {
        var nextName = string.IsNullOrWhiteSpace(update.Name) ? profile.Name : update.Name.Trim();
        var nextBindAddress = string.IsNullOrWhiteSpace(update.BindAddress) ? profile.BindAddress : update.BindAddress.Trim();
        var nextPort = update.Port ?? profile.Port;
        var nextUnitId = update.ClearUnitId == true ? null : update.UnitId ?? profile.UnitId;
        if (nextUnitId is < 0 or > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(update.UnitId), "UnitId must be null or 0..255.");
        }

        var nextByteOrder = ParseEnumOrDefault(update.ByteOrder, profile.ByteOrder);
        var nextWordOrder = ParseEnumOrDefault(update.WordOrder, profile.WordOrder);
        var nextWriteMode = ParseEnumOrDefault(update.WriteMode, profile.WriteMode);
        var nextReactionScope = ParseEnumOrDefault(update.ReactionTriggerScope, profile.ReactionTriggerScope);
        var nextStartupMode = ParseEnumOrDefault(update.StartupMemoryMode, profile.StartupMemoryMode);
        var nextResponseDelay = update.ResponseDelayMs ?? profile.ResponseDelayMs;
        var nextMaxRps = update.MaxRequestsPerSecond ?? profile.MaxRequestsPerSecond;
        var nextLogCapacity = update.LogCapacity ?? profile.LogCapacity;
        var nextAddressBase = update.AddressBase ?? profile.AddressBase;
        var nextShowClassic = update.ShowClassicAddresses ?? profile.ShowClassicAddresses;

        var candidate = new ServerProfile
        {
            Name = nextName,
            BindAddress = nextBindAddress,
            Port = nextPort,
            UnitId = nextUnitId,
            ByteOrder = nextByteOrder,
            WordOrder = nextWordOrder,
            WriteMode = nextWriteMode,
            ReactionTriggerScope = nextReactionScope,
            StartupMemoryMode = nextStartupMode,
            StartupSnapshot = profile.StartupSnapshot,
            ResponseDelayMs = nextResponseDelay,
            MaxRequestsPerSecond = nextMaxRps,
            LogCapacity = nextLogCapacity,
            AddressBase = nextAddressBase,
            ShowClassicAddresses = nextShowClassic
        };
        DomainValidator.ThrowIfInvalid(DomainValidator.ValidateServerSettings(candidate));

        if (apply)
        {
            profile.Name = nextName;
            profile.BindAddress = nextBindAddress;
            profile.Port = nextPort;
            profile.UnitId = nextUnitId;
            profile.ByteOrder = nextByteOrder;
            profile.WordOrder = nextWordOrder;
            profile.WriteMode = nextWriteMode;
            profile.ReactionTriggerScope = nextReactionScope;
            profile.StartupMemoryMode = nextStartupMode;
            profile.ResponseDelayMs = nextResponseDelay;
            profile.MaxRequestsPerSecond = nextMaxRps;
            profile.LogCapacity = nextLogCapacity;
            profile.AddressBase = nextAddressBase;
            profile.ShowClassicAddresses = nextShowClassic;
        }

        return new
        {
            Name = nextName,
            BindAddress = nextBindAddress,
            Port = nextPort,
            UnitId = nextUnitId,
            ByteOrder = nextByteOrder,
            WordOrder = nextWordOrder,
            WriteMode = nextWriteMode,
            ReactionTriggerScope = nextReactionScope,
            StartupMemoryMode = nextStartupMode,
            ResponseDelayMs = nextResponseDelay,
            MaxRequestsPerSecond = nextMaxRps,
            LogCapacity = nextLogCapacity,
            AddressBase = nextAddressBase,
            ShowClassicAddresses = nextShowClassic
        };
    }

    private static TEnum ParseEnumOrDefault<TEnum>(string? value, TEnum fallback)
        where TEnum : struct, Enum =>
        string.IsNullOrWhiteSpace(value)
            ? fallback
            : Enum.TryParse<TEnum>(value, ignoreCase: true, out var result)
                ? result
                : throw new ArgumentException($"'{value}' is not a valid {typeof(TEnum).Name} value.");

    private static int ResetRuntimeState<T>(IReadOnlyList<T> rules, int index, Action<T> reset, bool apply)
    {
        if (index < 0)
        {
            if (apply)
            {
                foreach (var rule in rules)
                {
                    reset(rule);
                }
            }

            return rules.Count;
        }

        if (index >= rules.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), "Rule index is outside the current list.");
        }

        if (apply)
        {
            reset(rules[index]);
        }

        return 1;
    }

    private static void ResetSimulationRuntimeState(SimulationRule rule)
    {
        rule.HitCount = 0;
        rule.LastUpdate = null;
        rule.LastRunTick = 0;
        rule.NextRunTick = 0;
        rule.StartedTick = 0;
        rule.CurrentValue = 0;
        rule.CurrentDirection = 1;
        rule.LastValueDisplay = "";
        rule.LastError = "";
    }

    private static void ResetFaultRuntimeState(FaultRule rule)
    {
        rule.HitCount = 0;
        rule.LastHit = null;
    }

    private static void ResetReactionRuntimeState(WriteReactionRule rule)
    {
        rule.HitCount = 0;
        rule.LastHit = null;
    }

    private static string Json(object value) => JsonSerializer.Serialize(value, ProjectStore.JsonOptions);

    private sealed class ServerSettingsUpdate
    {
        public string? Name { get; set; }
        public string? BindAddress { get; set; }
        public int? Port { get; set; }
        public int? UnitId { get; set; }
        public bool? ClearUnitId { get; set; }
        public string? ByteOrder { get; set; }
        public string? WordOrder { get; set; }
        public string? WriteMode { get; set; }
        public string? ReactionTriggerScope { get; set; }
        public string? StartupMemoryMode { get; set; }
        public int? ResponseDelayMs { get; set; }
        public int? MaxRequestsPerSecond { get; set; }
        public int? LogCapacity { get; set; }
        public int? AddressBase { get; set; }
        public bool? ShowClassicAddresses { get; set; }
    }

    private sealed class McpSettingsUpdate
    {
        public bool? Enabled { get; set; }
        public int? Port { get; set; }
        public string? AccessToken { get; set; }
        public bool? RegenerateToken { get; set; }
        public bool? RequireToken { get; set; }
        public bool? AllowMutations { get; set; }
    }
}
