using ModbusLab.Models;
using ModbusLab.Runtime;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace ModbusLab;

public sealed partial class ModbusTcpServer(ServerProfile profile, ModbusDataStore store)
{
    private readonly ServerProfile _profile = profile;
    private readonly ModbusDataStore _store = store;
    private readonly ConcurrentDictionary<string, ClientRuntime> _clients = [];
    private readonly ConcurrentDictionary<byte, long> _functionCounts = [];
    private readonly ConcurrentDictionary<string, BlockAccessRuntime> _blocks = [];
    private readonly List<ModbusLogEntry> _logs = [];
    private readonly Lock _logSync = new();
    private readonly Lock _throttleSync = new();
    private CancellationTokenSource? _cts;
    private TcpListener? _listener;
    private long _requestCount;
    private long _errorCount;
    private long _exceptionCount;
    private long _bytesIn;
    private long _bytesOut;
    private long _totalConnections;
    private long _lastLatencyTicks;
    private long _totalLatencyTicks;
    private long _throttleSecond;
    private int _throttleCount;

    public bool IsRunning { get; private set; }
    public string? LastError { get; private set; }

    public async Task StartAsync(Action? initializeBeforeAcceptingClients = null)
    {
        if (IsRunning)
        {
            return;
        }

        LastError = null;
        var ip = IPAddress.Parse(_profile.BindAddress);
        var listener = new TcpListener(ip, _profile.Port);
        listener.Server.ExclusiveAddressUse = true;
        try
        {
            listener.Start();
            initializeBeforeAcceptingClients?.Invoke();
            _listener = listener;
            _cts = new CancellationTokenSource();
            IsRunning = true;
            _ = Task.Run(() => AcceptLoopAsync(_cts.Token));
            await Task.CompletedTask;
        }
        catch
        {
            listener.Stop();
            _listener = null;
            _cts?.Dispose();
            _cts = null;
            IsRunning = false;
            throw;
        }
    }

    public void Stop()
    {
        IsRunning = false;
        var cts = _cts;
        var listener = _listener;
        _cts = null;
        cts?.Cancel();
        listener?.Stop();
        foreach (var client in _clients.Values)
        {
            client.Close();
        }

        cts?.Dispose();
    }

    public void DisconnectClient(string key)
    {
        if (_clients.TryGetValue(key, out var client))
        {
            client.Close();
        }
    }

    public ServerMetricsSnapshot GetMetricsSnapshot()
    {
        var requests = Interlocked.Read(ref _requestCount);
        var totalLatency = Interlocked.Read(ref _totalLatencyTicks);
        return new ServerMetricsSnapshot
        {
            Requests = requests,
            Errors = Interlocked.Read(ref _errorCount),
            Exceptions = Interlocked.Read(ref _exceptionCount),
            BytesIn = Interlocked.Read(ref _bytesIn),
            BytesOut = Interlocked.Read(ref _bytesOut),
            ActiveClients = _clients.Values.Count(x => x.Active),
            TotalConnections = Interlocked.Read(ref _totalConnections),
            LastLatencyMs = TicksToMs(Interlocked.Read(ref _lastLatencyTicks)),
            AverageLatencyMs = requests == 0 ? 0 : TicksToMs(totalLatency / requests),
            FunctionCounts = _functionCounts.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value)
        };
    }

    public IReadOnlyList<ClientSnapshot> GetClientsSnapshot()
    {
        return [.. _clients.Values
            .OrderByDescending(x => x.Active)
            .ThenBy(x => x.Key)
            .Select(x => x.ToSnapshot())];
    }

    public IReadOnlyList<ModbusLogEntry> GetLogsSnapshot()
    {
        lock (_logSync)
        {
            return [.. _logs.Select(x => x.Clone())];
        }
    }

    public IReadOnlyList<BlockAccessSnapshot> GetBlocksSnapshot()
    {
        return [.. _blocks.Values
            .Select(x => x.ToSnapshot())
            .OrderBy(x => x.StartAddress)
            .ThenBy(x => x.EndAddress)
            .ThenBy(x => x.Count)
            .ThenBy(x => x.Client, StringComparer.Ordinal)
            .ThenBy(x => x.Area)
            .ThenBy(x => x.Access, StringComparer.Ordinal)
            .ThenBy(x => x.FunctionCode)];
    }

    public void ClearLogs()
    {
        lock (_logSync)
        {
            _logs.Clear();
        }
    }

    public void ClearLogs(IEnumerable<string> keys)
    {
        var keySet = keys.ToHashSet(StringComparer.Ordinal);
        if (keySet.Count == 0)
        {
            return;
        }

        lock (_logSync)
        {
            _logs.RemoveAll(x => keySet.Contains(x.Key));
        }
    }

    public void ResetStats()
    {
        Interlocked.Exchange(ref _requestCount, 0);
        Interlocked.Exchange(ref _errorCount, 0);
        Interlocked.Exchange(ref _exceptionCount, 0);
        Interlocked.Exchange(ref _bytesIn, 0);
        Interlocked.Exchange(ref _bytesOut, 0);
        Interlocked.Exchange(ref _totalConnections, _clients.Values.Count(x => x.Active));
        Interlocked.Exchange(ref _lastLatencyTicks, 0);
        Interlocked.Exchange(ref _totalLatencyTicks, 0);
        _functionCounts.Clear();
    }

    public void ClearBlocks()
    {
        _blocks.Clear();
    }

    public void ClearBlocks(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            _blocks.TryRemove(key, out _);
        }
    }

    public void ApplyLocalWriteReactions(MemoryArea area, int startAddress, int count)
    {
        if (_profile.ReactionTriggerScope == WriteReactionTriggerScope.ClientWritesOnly ||
            (_profile.ReactionTriggerScope == WriteReactionTriggerScope.ClientAndLocalWritesWhenRunning && !IsRunning) ||
            count <= 0)
        {
            return;
        }

        try
        {
            var length = Math.Clamp(count, 1, 10_000);
            if (area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
            {
                var values = _store.ReadBits(area, startAddress, length, markAccess: false)
                    .Select(x => x ? (ushort)1 : (ushort)0)
                    .ToArray();
                ApplyWriteReactions(area, startAddress, values, respectWriteMode: false);
                return;
            }

            ApplyWriteReactions(area, startAddress, _store.ReadRegisters(area, startAddress, length, markAccess: false), respectWriteMode: false);
        }
        catch (Exception ex) when (ex is ModbusException or ArgumentOutOfRangeException or ArgumentException)
        {
            // Local UI edits should not destabilize the server loop.
        }
    }

    public void ClearInactiveClients()
    {
        foreach (var item in _clients.Where(x => !x.Value.Active).ToList())
        {
            _clients.TryRemove(item.Key, out _);
        }
    }

    public void ClearInactiveClients(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            if (_clients.TryGetValue(key, out var client) && !client.Active)
            {
                _clients.TryRemove(key, out _);
            }
        }
    }
}
