using ModbusLab.Models;
using ModbusLab.Runtime;
using ModbusLab.Validation;
using System.Collections.ObjectModel;
using System.Net;
using System.Net.Sockets;

namespace ModbusLab.ViewModels;

public sealed class MainWindowViewModel(ProjectModel project, IReadOnlyList<ValidationIssue>? projectWarnings = null)
{
    private LastMetricSample? _lastSample;
    private readonly Dictionary<string, ClientRateSample> _clientSamples = [];
    private readonly Dictionary<string, MetricSmoother> _metricSmoothers = [];
    private Guid? _clientRowsProfileId;
    private Guid? _blockRowsProfileId;
    private Guid? _logRowsProfileId;
    private Guid? _functionRowsProfileId;

    public ProjectModel Project { get; } = project;
    public Dictionary<Guid, ServerRuntime> Runtimes { get; } = [];
    public ObservableCollection<ServerInstanceViewModel> Instances { get; } = [];
    public ObservableCollection<MemoryRow> MemoryRows { get; } = [];
    public ObservableCollection<ClientSnapshot> ClientRows { get; } = [];
    public ObservableCollection<BlockAccessSnapshot> BlockRows { get; } = [];
    public ObservableCollection<ModbusLogEntry> LogRows { get; } = [];
    public ObservableCollection<FunctionCountRow> FunctionRows { get; } = [];
    public DateTimeOffset? LastSavedAt { get; private set; }
    public string? LastSaveError { get; private set; }
    public IReadOnlyList<ValidationIssue> ProjectWarnings { get; private set; } = projectWarnings ?? [];

    public ServerRuntime? SelectedRuntime { get; set; }

    public void InitializeRuntimes()
    {
        Runtimes.Clear();
        foreach (var profile in Project.Servers)
        {
            Runtimes[profile.Id] = new ServerRuntime(profile);
        }
    }

    public void NormalizeGlobalAddressDisplaySettings()
    {
        if (Project.Servers.FirstOrDefault(x => x.AddressBase != Project.AddressBase || x.ShowClassicAddresses != Project.ShowClassicAddresses) is not { } source)
        {
            return;
        }

        if (Project.AddressBase == 0 && Project.ShowClassicAddresses)
        {
            Project.AddressBase = source.AddressBase;
            Project.ShowClassicAddresses = source.ShowClassicAddresses;
        }
    }

    public void ApplyGlobalAddressDisplaySettings()
    {
        foreach (var profile in Project.Servers)
        {
            profile.AddressBase = Project.AddressBase;
            profile.ShowClassicAddresses = Project.ShowClassicAddresses;
        }
    }

    public void RefreshInstanceList(Guid? selectedId = null)
    {
        selectedId ??= SelectedRuntime?.Profile.Id;
        Instances.Clear();
        foreach (var runtime in Runtimes.Values.OrderBy(x => x.Profile.Name))
        {
            Instances.Add(new ServerInstanceViewModel(runtime));
        }

        SelectedRuntime = selectedId.HasValue
            ? Instances.FirstOrDefault(x => x.Runtime.Profile.Id == selectedId.Value)?.Runtime
            : null;
    }

    public ServerRuntime AddServer()
    {
        var profile = ServerProfile.CreateDefault($"Server {Project.Servers.Count + 1}", "0.0.0.0", NextAvailablePort());
        Project.Servers.Add(profile);
        var runtime = new ServerRuntime(profile);
        Runtimes[profile.Id] = runtime;
        SelectedRuntime = runtime;
        RefreshInstanceList(profile.Id);
        SaveNow();
        return runtime;
    }

    public ServerRuntime? CloneSelectedServer()
    {
        if (SelectedRuntime is not { } runtime)
        {
            return null;
        }

        var clone = runtime.Profile.CloneAs($"{runtime.Profile.Name} copy", NextAvailablePort());
        DomainValidator.ThrowIfInvalid(new ValidationResult<ServerProfile>(clone, DomainValidator.ValidateProject(
            new ProjectModel { Servers = [clone] })));
        Project.Servers.Add(clone);
        var cloneRuntime = new ServerRuntime(clone);
        Runtimes[clone.Id] = cloneRuntime;
        SelectedRuntime = cloneRuntime;
        RefreshInstanceList(clone.Id);
        SaveNow();
        return cloneRuntime;
    }

    public ServerRuntime ImportServer(ServerProfile importedProfile)
    {
        var imported = PrepareImportedServer(importedProfile);

        Project.Servers.Add(imported);
        var runtime = new ServerRuntime(imported);
        Runtimes[imported.Id] = runtime;
        SelectedRuntime = runtime;
        RefreshInstanceList(imported.Id);
        SaveNow();
        return runtime;
    }

    public ServerProfile PrepareImportedServer(ServerProfile importedProfile)
    {
        ProjectStore.NormalizeServer(importedProfile);
        var name = NextImportedServerName(importedProfile.Name);
        var imported = importedProfile.CloneAs(name, NextAvailablePort());
        imported.Id = Guid.NewGuid();
        imported.WasRunningOnShutdown = false;
        ProjectStore.NormalizeServer(imported);
        DomainValidator.ThrowIfInvalid(new ValidationResult<ServerProfile>(imported, DomainValidator.ValidateProject(
            new ProjectModel { Servers = [imported] })));
        return imported;
    }

    public ServerRuntime? DeleteSelectedServer()
    {
        if (SelectedRuntime is not { } runtime)
        {
            return null;
        }

        runtime.Server.Stop();
        runtime.Simulator.Stop();
        Project.Servers.Remove(runtime.Profile);
        Runtimes.Remove(runtime.Profile.Id);

        if (Project.Servers.Count == 0)
        {
            return AddServer();
        }

        var next = Runtimes.Values.OrderBy(x => x.Profile.Name).FirstOrDefault();
        SelectedRuntime = next;
        RefreshInstanceList(next?.Profile.Id);
        SaveNow();
        return next;
    }

    public async Task<string?> StartRuntimeAsync(ServerRuntime runtime)
    {
        if (runtime.Server.IsRunning)
        {
            return null;
        }

        if (FindRunningEndpointConflict(runtime) is { } conflict)
        {
            return conflict;
        }

        try
        {
            await runtime.Server.StartAsync(() => ApplyStartupMemory(runtime));
            ApplyRequestedSimulationState(runtime);
            return null;
        }
        catch (SocketException ex)
        {
            return BuildSocketStartError(runtime.Profile, ex);
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public async Task<IReadOnlyList<string>> StartAllAsync()
    {
        var errors = new List<string>();
        foreach (var runtime in Runtimes.Values)
        {
            var error = await StartRuntimeAsync(runtime);
            if (!string.IsNullOrWhiteSpace(error))
            {
                errors.Add(error);
            }
        }

        RefreshInstanceList();
        return errors;
    }

    private string? FindRunningEndpointConflict(ServerRuntime runtime)
    {
        foreach (var other in Runtimes.Values)
        {
            if (ReferenceEquals(other, runtime) || !other.Server.IsRunning)
            {
                continue;
            }

            if (EndpointsConflict(runtime.Profile, other.Profile))
            {
                return $"Cannot start '{runtime.Profile.Name}' on {runtime.Profile.Endpoint}.\r\n\r\n" +
                       $"The endpoint conflicts with running server '{other.Profile.Name}' on {other.Profile.Endpoint}.";
            }
        }

        return null;
    }

    private static bool EndpointsConflict(ServerProfile candidate, ServerProfile running)
    {
        if (candidate.Port != running.Port ||
            !IPAddress.TryParse(candidate.BindAddress, out var candidateAddress) ||
            !IPAddress.TryParse(running.BindAddress, out var runningAddress))
        {
            return false;
        }

        if (candidateAddress.Equals(runningAddress))
        {
            return true;
        }

        return IsWildcard(candidateAddress, runningAddress.AddressFamily) ||
               IsWildcard(runningAddress, candidateAddress.AddressFamily);
    }

    private static bool IsWildcard(IPAddress address, System.Net.Sockets.AddressFamily family)
    {
        return address.AddressFamily == family &&
               (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any));
    }

    public void StopRuntime(ServerRuntime runtime)
    {
        runtime.Server.Stop();
        runtime.Simulator.Stop();
        RefreshInstanceList(runtime.Profile.Id);
    }

    public void SetSimulationRequested(ServerRuntime runtime, bool requested)
    {
        runtime.SimulationRequested = requested;
        ApplyRequestedSimulationState(runtime);
    }

    public static void ApplyRequestedSimulationState(ServerRuntime runtime)
    {
        if (runtime.SimulationRequested && runtime.Server.IsRunning)
        {
            runtime.Simulator.Start();
        }
        else
        {
            runtime.Simulator.Stop();
        }
    }

    public void StopAll()
    {
        foreach (var runtime in Runtimes.Values)
        {
            runtime.Server.Stop();
            runtime.Simulator.Stop();
        }

        RefreshInstanceList();
    }

    public void RefreshMemory(MemoryArea area, int start, int count)
    {
        if (SelectedRuntime is not { } runtime)
        {
            MemoryRows.Clear();
            return;
        }

        var size = runtime.Store.GetSize(area);
        start = Math.Clamp(start, 0, Math.Max(0, size - 1));
        count = Math.Clamp(count, 1, 500);
        count = Math.Min(count, size - start);

        var rows = new List<MemoryRow>(count);
        for (var i = 0; i < count; i++)
        {
            var offset = start + i;
            var value = runtime.Store.GetValue(area, offset);
            var access = runtime.Store.GetRecentAccess(area, offset, TimeSpan.FromSeconds(2));
            var lastAccessTime = runtime.Store.GetLastAccessTime(area, offset);
            rows.Add(MemoryRow.Create(runtime.Profile, area, offset, value, access, lastAccessTime));
        }

        if (CanUpdateMemoryRowsInPlace(rows))
        {
            for (var i = 0; i < rows.Count; i++)
            {
                MemoryRows[i].UpdateFrom(rows[i]);
            }

            return;
        }

        MemoryRows.Clear();
        foreach (var row in rows)
        {
            MemoryRows.Add(row);
        }
    }

    private bool CanUpdateMemoryRowsInPlace(List<MemoryRow> rows)
    {
        if (MemoryRows.Count != rows.Count)
        {
            return false;
        }

        for (var i = 0; i < rows.Count; i++)
        {
            if (MemoryRows[i].Area != rows[i].Area || MemoryRows[i].Offset != rows[i].Offset)
            {
                return false;
            }
        }

        return true;
    }

    public void SetMemoryValue(MemoryRow row, string value)
    {
        if (SelectedRuntime is not { } runtime)
        {
            return;
        }

        runtime.Store.SetValue(row.Area, row.Offset, value, markAccess: false);
        runtime.Server.ApplyLocalWriteReactions(row.Area, row.Offset, 1);
        SaveNow(createBackup: false);
    }

    public void ClearMemory(MemoryArea area)
    {
        if (SelectedRuntime is { } runtime)
        {
            runtime.Store.ClearArea(area, markAccess: false);
            runtime.Server.ApplyLocalWriteReactions(area, 0, GetMemoryAreaLength(runtime.Profile.Memory, area));
        }

        RefreshMemory(area, 0, 500);
        SaveNow();
    }

    public void ClearMemoryRows(IEnumerable<MemoryRow> rows)
    {
        if (SelectedRuntime is not { } runtime)
        {
            return;
        }

        foreach (var row in rows)
        {
            runtime.Store.SetValue(row.Area, row.Offset, row.IsBitArea ? "0" : "0", markAccess: false);
            runtime.Server.ApplyLocalWriteReactions(row.Area, row.Offset, 1);
        }

        SaveNow(createBackup: false);
    }

    public void CaptureStartupSnapshot()
    {
        if (SelectedRuntime is not { } runtime)
        {
            return;
        }

        runtime.Profile.StartupSnapshot = runtime.Store.CreateMemorySnapshot();
        runtime.Profile.StartupMemoryMode = StartupMemoryMode.RestoreSnapshot;
        SaveNow();
    }

    public LiveViewSnapshot RefreshLiveSnapshot(
        bool freezeStats = false,
        bool freezeClients = false,
        bool freezeBlocks = false,
        bool freezeLogs = false)
    {
        foreach (var item in Instances)
        {
            item.Refresh();
        }

        if (SelectedRuntime is not { } runtime)
        {
            ClientRows.Clear();
            BlockRows.Clear();
            _clientRowsProfileId = null;
            _blockRowsProfileId = null;
            return EmptySnapshot(null);
        }

        var metrics = runtime.Server.GetMetricsSnapshot();
        var now = DateTimeOffset.Now;
        var rps = 0d;
        var inRate = 0d;
        var outRate = 0d;
        if (_lastSample is not null && _lastSample.ProfileId == runtime.Profile.Id)
        {
            var seconds = Math.Max(0.001, (now - _lastSample.Timestamp).TotalSeconds);
            rps = (metrics.Requests - _lastSample.Requests) / seconds;
            inRate = (metrics.BytesIn - _lastSample.BytesIn) / seconds;
            outRate = (metrics.BytesOut - _lastSample.BytesOut) / seconds;
        }

        _lastSample = new LastMetricSample(runtime.Profile.Id, now, metrics.Requests, metrics.BytesIn, metrics.BytesOut);
        var profileKey = runtime.Profile.Id.ToString("N");
        rps = SmoothMetric($"{profileKey}:server:rps", rps, now);
        inRate = SmoothMetric($"{profileKey}:server:in", inRate, now);
        outRate = SmoothMetric($"{profileKey}:server:out", outRate, now);
        metrics.LastLatencyMs = SmoothLatency($"{profileKey}:server:last-latency", metrics.LastLatencyMs, now);
        var functions = freezeStats ? FunctionRows : RefreshFunctionCounts(runtime, metrics);
        var clients = freezeClients ? ClientRows : RefreshClients(runtime, now);
        var blocks = freezeBlocks ? BlockRows : RefreshBlocks(runtime);
        var logs = freezeLogs ? LogRows : RefreshLogs(runtime);

        return new LiveViewSnapshot(
            runtime,
            metrics,
            rps,
            inRate,
            outRate,
            functions,
            clients,
            blocks,
            logs,
            runtime.Profile.SimulationRules,
            runtime.Profile.FaultRules);
    }

    private ObservableCollection<FunctionCountRow> RefreshFunctionCounts(ServerRuntime runtime, ServerMetricsSnapshot metrics)
    {
        if (_functionRowsProfileId != runtime.Profile.Id)
        {
            FunctionRows.Clear();
            _functionRowsProfileId = runtime.Profile.Id;
        }

        var fresh = metrics.FunctionCounts
            .OrderBy(x => x.Key)
            .Select(x => FunctionCountRow.Create(x.Key, x.Value, metrics.Requests))
            .ToList();

        for (var i = 0; i < fresh.Count; i++)
        {
            var source = fresh[i];
            var existingIndex = IndexOfFunction(source.Key);
            if (existingIndex < 0)
            {
                FunctionRows.Insert(i, source);
                continue;
            }

            var existing = FunctionRows[existingIndex];
            existing.UpdateFrom(source);
            if (existingIndex != i)
            {
                FunctionRows.Move(existingIndex, i);
            }
        }

        var keys = fresh.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        for (var i = FunctionRows.Count - 1; i >= 0; i--)
        {
            if (i >= fresh.Count || !keys.Contains(FunctionRows[i].Key))
            {
                FunctionRows.RemoveAt(i);
            }
        }

        return FunctionRows;
    }

    private int IndexOfFunction(string key)
    {
        for (var i = 0; i < FunctionRows.Count; i++)
        {
            if (string.Equals(FunctionRows[i].Key, key, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private ObservableCollection<ClientSnapshot> RefreshClients(ServerRuntime runtime, DateTimeOffset now)
    {
        if (_clientRowsProfileId != runtime.Profile.Id)
        {
            ClientRows.Clear();
            _clientRowsProfileId = runtime.Profile.Id;
        }

        var fresh = runtime.Server.GetClientsSnapshot().ToList();
        foreach (var client in fresh)
        {
            var sampleKey = $"{runtime.Profile.Id}:{client.Key}";
            var previous = _clientSamples.GetValueOrDefault(sampleKey);
            var seconds = previous is null ? 1 : Math.Max(0.1, (now - previous.Timestamp).TotalSeconds);
            client.Rps = previous is null ? 0 : (client.Requests - previous.Requests) / seconds;
            client.InRateBytes = previous is null ? 0 : (client.BytesIn - previous.BytesIn) / seconds;
            client.OutRateBytes = previous is null ? 0 : (client.BytesOut - previous.BytesOut) / seconds;
            client.Rps = SmoothMetric($"{sampleKey}:rps", client.Rps, now);
            client.InRateBytes = SmoothMetric($"{sampleKey}:in", client.InRateBytes, now);
            client.OutRateBytes = SmoothMetric($"{sampleKey}:out", client.OutRateBytes, now);
            client.LastLatencyMs = SmoothLatency($"{sampleKey}:last-latency", client.LastLatencyMs, now);
            _clientSamples[sampleKey] = new ClientRateSample(now, client.Requests, client.BytesIn, client.BytesOut);
        }

        var activeKeys = fresh.Select(x => $"{runtime.Profile.Id}:{x.Key}").ToHashSet(StringComparer.Ordinal);
        foreach (var stale in _clientSamples.Keys.Where(x => x.StartsWith($"{runtime.Profile.Id}:", StringComparison.Ordinal) && !activeKeys.Contains(x)).ToList())
        {
            _clientSamples.Remove(stale);
            RemoveSmoothers(stale);
        }

        UpdateClientRows(fresh);
        return ClientRows;
    }

    private void UpdateClientRows(List<ClientSnapshot> fresh)
    {
        for (var i = 0; i < fresh.Count; i++)
        {
            var source = fresh[i];
            var existingIndex = IndexOfClient(source.Key);
            if (existingIndex < 0)
            {
                ClientRows.Insert(i, source);
                continue;
            }

            var existing = ClientRows[existingIndex];
            existing.UpdateFrom(source);
            if (existingIndex != i)
            {
                ClientRows.Move(existingIndex, i);
            }
        }

        var keys = fresh.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        for (var i = ClientRows.Count - 1; i >= 0; i--)
        {
            if (i >= fresh.Count || !keys.Contains(ClientRows[i].Key))
            {
                ClientRows.RemoveAt(i);
            }
        }
    }

    private int IndexOfClient(string key)
    {
        for (var i = 0; i < ClientRows.Count; i++)
        {
            if (string.Equals(ClientRows[i].Key, key, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private ObservableCollection<BlockAccessSnapshot> RefreshBlocks(ServerRuntime runtime)
    {
        if (_blockRowsProfileId != runtime.Profile.Id)
        {
            BlockRows.Clear();
            _blockRowsProfileId = runtime.Profile.Id;
        }

        var fresh = runtime.Server.GetBlocksSnapshot().Take(500).ToList();
        for (var i = 0; i < fresh.Count; i++)
        {
            var source = fresh[i];
            var existingIndex = IndexOfBlock(source.Key);
            if (existingIndex < 0)
            {
                BlockRows.Insert(i, source);
                continue;
            }

            var existing = BlockRows[existingIndex];
            existing.UpdateFrom(source);
            if (existingIndex != i)
            {
                BlockRows.Move(existingIndex, i);
            }
        }

        var keys = fresh.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        for (var i = BlockRows.Count - 1; i >= 0; i--)
        {
            if (i >= fresh.Count || !keys.Contains(BlockRows[i].Key))
            {
                BlockRows.RemoveAt(i);
            }
        }

        return BlockRows;
    }

    private int IndexOfBlock(string key)
    {
        for (var i = 0; i < BlockRows.Count; i++)
        {
            if (string.Equals(BlockRows[i].Key, key, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private ObservableCollection<ModbusLogEntry> RefreshLogs(ServerRuntime runtime)
    {
        if (_logRowsProfileId != runtime.Profile.Id)
        {
            LogRows.Clear();
            _logRowsProfileId = runtime.Profile.Id;
        }

        var fresh = runtime.Server.GetLogsSnapshot();
        for (var i = 0; i < fresh.Count; i++)
        {
            var source = fresh[i];
            var existingIndex = IndexOfLog(source.Key);
            if (existingIndex < 0)
            {
                LogRows.Insert(i, source);
                continue;
            }

            var existing = LogRows[existingIndex];
            existing.UpdateFrom(source);
            if (existingIndex != i)
            {
                LogRows.Move(existingIndex, i);
            }
        }

        var keys = fresh.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        for (var i = LogRows.Count - 1; i >= 0; i--)
        {
            if (i >= fresh.Count || !keys.Contains(LogRows[i].Key))
            {
                LogRows.RemoveAt(i);
            }
        }

        return LogRows;
    }

    private int IndexOfLog(string key)
    {
        for (var i = 0; i < LogRows.Count; i++)
        {
            if (string.Equals(LogRows[i].Key, key, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    public static void RefreshWatchValues(ServerRuntime runtime)
    {
        foreach (var item in runtime.Profile.WatchItems)
        {
            var validation = DomainValidator.ValidateWatch(item, runtime.Profile.WatchItems, item);
            if (!validation.IsValid)
            {
                item.DisplayValue = "n/a";
                continue;
            }

            var normalized = validation.NormalizedValue;
            try
            {
                item.DisplayValue = runtime.Store.ReadFormattedWatchValue(
                    normalized.Area,
                    normalized.Address,
                    normalized.DataType,
                    normalized.Count,
                    normalized.StringFormat,
                    runtime.Profile.ByteOrder,
                    runtime.Profile.WordOrder,
                    markAccess: false);
            }
            catch (Exception ex) when (ex is ModbusException or ArgumentException or OverflowException)
            {
                item.DisplayValue = "n/a";
            }
        }
    }

    public void WriteWatchValue(ServerRuntime runtime, WatchItem item, string value)
    {
        var validation = DomainValidator.ValidateWatch(item, runtime.Profile.WatchItems, item);
        DomainValidator.ThrowIfInvalid(validation);
        DomainValidator.ThrowIfInvalid(DomainValidator.ValidateWatchValue(validation.NormalizedValue, value, runtime.Profile.ByteOrder, runtime.Profile.WordOrder));
        CopyNormalizedWatch(validation.NormalizedValue, item);
        runtime.Store.WriteFormattedWatchValue(
            item.Area,
            item.Address,
            item.DataType,
            item.Count,
            item.StringFormat,
            value,
            runtime.Profile.ByteOrder,
            runtime.Profile.WordOrder,
            markAccess: false);
        runtime.Server.ApplyLocalWriteReactions(item.Area, item.Address, GetWatchRangeLength(item));
        RefreshWatchValues(runtime);
        SaveNow(createBackup: false);
    }

    public static void NormalizeWatchItem(WatchItem item)
    {
        CopyNormalizedWatch(DomainValidator.ValidateWatch(item).NormalizedValue, item);
    }

    private static void CopyNormalizedWatch(WatchItem source, WatchItem target)
    {
        target.Enabled = source.Enabled;
        target.Name = source.Name;
        target.Area = source.Area;
        target.Address = source.Address;
        target.DataType = source.DataType;
        target.Count = source.Count;
        target.StringFormat = source.StringFormat;
    }

    private static int GetWatchRangeLength(WatchItem item)
    {
        var dataType = WatchDataTypes.NormalizeForArea(item.Area, item.DataType);
        if (item.Area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            return 1;
        }

        return dataType == WatchDataTypes.String
            ? Math.Clamp(item.Count, 1, 125)
            : WatchDataTypes.RegisterCount(dataType);
    }

    private static int GetMemoryAreaLength(MemoryImage memory, MemoryArea area)
    {
        return area switch
        {
            MemoryArea.Coils => memory.Coils.Length,
            MemoryArea.DiscreteInputs => memory.DiscreteInputs.Length,
            MemoryArea.HoldingRegisters => memory.HoldingRegisters.Length,
            MemoryArea.InputRegisters => memory.InputRegisters.Length,
            _ => 0
        };
    }

    public void ResetStats()
    {
        SelectedRuntime?.Server.ResetStats();
        _lastSample = null;
        if (SelectedRuntime is { } runtime)
        {
            RemoveSmoothers(runtime.Profile.Id.ToString("N"));
        }
    }

    private double SmoothMetric(string key, double value, DateTimeOffset timestamp)
    {
        if (!_metricSmoothers.TryGetValue(key, out var smoother))
        {
            smoother = new MetricSmoother(timeConstantSeconds: 2.2);
            _metricSmoothers[key] = smoother;
        }

        return smoother.Next(value, timestamp);
    }

    private double SmoothLatency(string key, double value, DateTimeOffset timestamp)
    {
        if (value <= 0)
        {
            _metricSmoothers.Remove(key);
            return 0;
        }

        if (!_metricSmoothers.TryGetValue(key, out var smoother))
        {
            smoother = new MetricSmoother(timeConstantSeconds: 1.4);
            _metricSmoothers[key] = smoother;
        }

        return smoother.Next(value, timestamp);
    }

    private void RemoveSmoothers(string keyPrefix)
    {
        foreach (var key in _metricSmoothers.Keys.Where(x => x.StartsWith(keyPrefix, StringComparison.Ordinal)).ToList())
        {
            _metricSmoothers.Remove(key);
        }
    }

    public ProjectSaveResult SaveNow(bool createBackup = true)
    {
        ProjectWarnings = DomainValidator.ValidateProject(Project);
        var result = ProjectStore.Save(Project, createBackup);
        LastSaveError = result.Success ? null : result.ErrorMessage ?? "The project could not be saved.";
        if (result.SavedAt.HasValue)
        {
            LastSavedAt = result.SavedAt;
        }

        return result;
    }

    public int NextAvailablePort()
    {
        var used = Project.Servers.Select(x => x.Port).ToHashSet();
        for (var port = 1502; port <= 1600; port++)
        {
            if (!used.Contains(port))
            {
                return port;
            }
        }

        return 1502 + Project.Servers.Count;
    }

    private string NextImportedServerName(string? sourceName)
    {
        var baseName = string.IsNullOrWhiteSpace(sourceName) ? "Server" : sourceName.Trim();
        var used = Project.Servers.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(baseName))
        {
            return baseName;
        }

        var candidate = $"{baseName} import";
        if (!used.Contains(candidate))
        {
            return candidate;
        }

        for (var index = 2; ; index++)
        {
            candidate = $"{baseName} import {index}";
            if (!used.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    public static void ApplyStartupMemory(ServerRuntime runtime)
    {
        switch (runtime.Profile.StartupMemoryMode)
        {
            case StartupMemoryMode.ClearOnStartup:
                runtime.Store.ClearAllMemory(markAccess: false);
                break;
            case StartupMemoryMode.RestoreSnapshot when runtime.Profile.StartupSnapshot is not null:
                runtime.Store.ApplyMemoryImage(runtime.Profile.StartupSnapshot, markAccess: false);
                break;
        }
    }

    public static string BuildSocketStartError(ServerProfile profile, SocketException ex)
    {
        var message = $"Cannot start '{profile.Name}' on {profile.Endpoint}.\r\n\r\n{ex.Message}";
        if (profile.Port == 502)
        {
            message += "\r\n\r\nPort 502 can require administrator rights. Try running ModbusLab as administrator or use a high test port such as 1502.";
        }

        if (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            message += "\r\n\r\nThe endpoint is already in use.";
        }

        if (ex.SocketErrorCode == SocketError.AddressNotAvailable)
        {
            message += "\r\n\r\nThe bind address is not assigned to this PC.";
        }

        return message;
    }

    private static LiveViewSnapshot EmptySnapshot(ServerRuntime? runtime)
    {
        return new LiveViewSnapshot(runtime, null, 0, 0, 0, [], [], [], [], [], []);
    }

    private sealed class MetricSmoother(double timeConstantSeconds)
    {
        private readonly double _timeConstantSeconds = Math.Max(0.1, timeConstantSeconds);
        private DateTimeOffset? _lastTimestamp;
        private double _value;

        public double Next(double sample, DateTimeOffset timestamp)
        {
            sample = Math.Max(0, sample);
            if (_lastTimestamp is not { } lastTimestamp)
            {
                _lastTimestamp = timestamp;
                _value = sample;
                return _value;
            }

            var seconds = Math.Clamp((timestamp - lastTimestamp).TotalSeconds, 0.001, 10);
            var alpha = 1 - Math.Exp(-seconds / _timeConstantSeconds);
            _value += alpha * (sample - _value);
            _lastTimestamp = timestamp;
            return _value;
        }
    }
}
