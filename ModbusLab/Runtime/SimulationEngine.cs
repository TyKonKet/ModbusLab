using ModbusLab.Models;

namespace ModbusLab.Runtime;

public sealed class SimulationEngine(ServerProfile profile, ModbusDataStore store, ModbusTcpServer server)
{
    private readonly ServerProfile _profile = profile;
    private readonly ModbusDataStore _store = store;
    private readonly ModbusTcpServer _server = server;
    private readonly Random _random = new();
    private CancellationTokenSource? _cts;

    public bool IsRunning { get; private set; }

    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        foreach (var rule in _profile.SimulationRules)
        {
            rule.StartedTick = 0;
            rule.NextRunTick = 0;
            rule.LastRunTick = 0;
        }

        IsRunning = true;
        _ = Task.Run(() => LoopAsync(_cts.Token));
    }

    public void Stop()
    {
        IsRunning = false;
        _cts?.Cancel();
    }

    private async Task LoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var now = Environment.TickCount64;
            foreach (var rule in _profile.SimulationRules.ToList())
            {
                if (!rule.Enabled || rule.Mode == SimulationMode.Disabled)
                {
                    continue;
                }

                var period = Math.Max(50, rule.PeriodMs);
                if (rule.StartedTick == 0)
                {
                    rule.StartedTick = now;
                    rule.NextRunTick = now + Math.Max(0, rule.InitialDelayMs);
                }

                if (rule.MaxHits > 0 && rule.HitCount >= rule.MaxHits)
                {
                    continue;
                }

                var activeElapsed = now - rule.StartedTick - Math.Max(0, rule.InitialDelayMs);
                if (rule.DurationMs > 0 && activeElapsed >= rule.DurationMs)
                {
                    continue;
                }

                if (now < rule.NextRunTick)
                {
                    continue;
                }

                rule.LastRunTick = now;
                rule.HitCount++;
                rule.LastUpdate = DateTimeOffset.Now;
                ApplyRule(rule, now);
                rule.NextRunTick = now + NextPeriod(period, Math.Max(0, rule.JitterMs));
            }

            try
            {
                await Task.Delay(50, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void ApplyRule(SimulationRule rule, long tick)
    {
        try
        {
            if (rule.TargetKind == SimulationTargetKind.Watch)
            {
                ApplyWatchRule(rule, tick);
                return;
            }

            ApplyAddressRule(rule, tick);
        }
        catch (Exception ex) when (ex is ModbusException or InvalidOperationException or FormatException or OverflowException or ArgumentException)
        {
            rule.LastError = ex.Message;
        }
    }

    private void ApplyAddressRule(SimulationRule rule, long tick)
    {
        var count = Math.Max(1, rule.Count);
        var elapsed = GetElapsed(rule, tick);
        var values = new double[count];

        for (var i = 0; i < count; i++)
        {
            var advanceState = rule.Mode == SimulationMode.Counter || i == 0;
            values[i] = SimulationSignalEvaluator.Evaluate(rule, elapsed, rule.HitCount, i, _random, advanceState);
        }

        if (rule.Area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            _store.WriteBits(rule.Area, rule.StartAddress, [.. values.Select(value => Math.Abs(value) > 0.00001)], markAccess: false);
        }
        else
        {
            _store.WriteRegisters(
                rule.Area,
                rule.StartAddress,
                [.. values.Select(value => (ushort)Math.Clamp((int)Math.Round(value), ushort.MinValue, ushort.MaxValue))],
                markAccess: false);
        }

        _server.ApplyLocalWriteReactions(rule.Area, rule.StartAddress, count);
        rule.LastValueDisplay = SimulationSignalEvaluator.FormatValue(values[^1]);

        rule.LastError = "";
    }

    private void ApplyWatchRule(SimulationRule rule, long tick)
    {
        var watch = _profile.WatchItems.FirstOrDefault(x => string.Equals(x.Name, rule.TargetWatchName, StringComparison.OrdinalIgnoreCase));
        if (watch is null)
        {
            throw new InvalidOperationException("Simulation watch target was not found.");
        }

        var value = SimulationSignalEvaluator.Evaluate(rule, GetElapsed(rule, tick), rule.HitCount, 0, _random, advanceState: true);
        var formatted = FormatWatchValue(watch, value);
        _store.WriteFormattedWatchValue(
            watch.Area,
            watch.Address,
            watch.DataType,
            watch.Count,
            watch.StringFormat,
            formatted,
            _profile.ByteOrder,
            _profile.WordOrder,
            markAccess: false);
        _server.ApplyLocalWriteReactions(watch.Area, watch.Address, GetWatchRangeLength(watch));
        rule.LastValueDisplay = formatted;
        rule.LastError = "";
    }

    private int NextPeriod(int period, int jitter)
    {
        if (jitter <= 0)
        {
            return period;
        }

        return Math.Max(50, period + _random.Next(-jitter, jitter + 1));
    }

    private static long GetElapsed(SimulationRule rule, long tick)
    {
        return Math.Max(0, tick - rule.StartedTick - Math.Max(0, rule.InitialDelayMs));
    }

    private static string FormatWatchValue(WatchItem watch, double value)
    {
        if (watch.DataType == WatchDataTypes.Bool || watch.Area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            return Math.Abs(value) > 0.00001 ? "true" : "false";
        }

        return SimulationSignalEvaluator.FormatValue(value);
    }

    private static int GetWatchRangeLength(WatchItem watch)
    {
        return watch.Area is MemoryArea.Coils or MemoryArea.DiscreteInputs
            ? 1
            : WatchDataTypes.IsVariableCount(watch.DataType)
                ? Math.Clamp(watch.Count, 1, 125)
                : WatchDataTypes.RegisterCount(watch.DataType);
    }
}
