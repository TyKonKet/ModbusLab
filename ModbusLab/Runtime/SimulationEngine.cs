using ModbusLab.Models;

namespace ModbusLab.Runtime;

public sealed class SimulationEngine(ServerProfile profile, ModbusDataStore store)
{
    private readonly ServerProfile _profile = profile;
    private readonly ModbusDataStore _store = store;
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
                if (rule.LastRunTick != 0 && now - rule.LastRunTick < period)
                {
                    continue;
                }

                rule.LastRunTick = now;
                rule.HitCount++;
                rule.LastUpdate = DateTimeOffset.Now;
                ApplyRule(rule, now);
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
        var count = Math.Max(1, rule.Count);
        var max = Math.Max(rule.Minimum, rule.Maximum);
        var min = Math.Min(rule.Minimum, rule.Maximum);

        for (var i = 0; i < count; i++)
        {
            var address = rule.StartAddress + i;
            var value = rule.Mode switch
            {
                SimulationMode.Counter => NextCounter(rule, min, max, i),
                SimulationMode.Sine => min + (Math.Sin((tick / Math.Max(1d, rule.PeriodMs)) + i) + 1) / 2 * (max - min),
                SimulationMode.Random => _random.NextDouble() * (max - min) + min,
                SimulationMode.Toggle => Convert.ToDouble(((tick / Math.Max(1, rule.PeriodMs)) + i) % 2 == 0),
                _ => 0
            };

            WriteValue(rule.Area, address, value);
        }
    }

    private static double NextCounter(SimulationRule rule, double min, double max, int offset)
    {
        if (rule.CurrentValue == 0)
        {
            rule.CurrentValue = min;
        }

        var value = rule.CurrentValue + offset;
        rule.CurrentValue += rule.Step == 0 ? 1 : rule.Step;
        if (rule.CurrentValue > max)
        {
            rule.CurrentValue = min;
        }

        return value;
    }

    private void WriteValue(MemoryArea area, int address, double value)
    {
        try
        {
            if (area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
            {
                _store.WriteBit(area, address, Math.Abs(value) > 0.00001, markAccess: false);
                return;
            }

            var rounded = (int)Math.Round(value);
            var register = (ushort)Math.Clamp(rounded, ushort.MinValue, ushort.MaxValue);
            _store.WriteRegister(area, address, register, markAccess: false);
        }
        catch
        {
            // Simulation rules are user editable; invalid ranges should not stop the app.
        }
    }
}
