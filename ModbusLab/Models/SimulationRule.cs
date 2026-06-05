using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ModbusLab.Models;
public sealed class SimulationRule : INotifyPropertyChanged
{
    private bool _enabled = true;
    private MemoryArea _area = MemoryArea.HoldingRegisters;
    private int _startAddress;
    private int _count = 1;
    private SimulationMode _mode = SimulationMode.Counter;
    private int _periodMs = 1000;
    private double _minimum;
    private double _maximum = 100;
    private double _step = 1;
    private double _currentValue;
    private long _lastRunTick;
    private long _hitCount;
    private DateTimeOffset? _lastUpdate;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool Enabled
    {
        get => _enabled;
        set => SetField(ref _enabled, value);
    }

    public MemoryArea Area
    {
        get => _area;
        set => SetField(ref _area, value);
    }

    public int StartAddress
    {
        get => _startAddress;
        set => SetField(ref _startAddress, value);
    }

    public int Count
    {
        get => _count;
        set => SetField(ref _count, value);
    }

    public SimulationMode Mode
    {
        get => _mode;
        set => SetField(ref _mode, value);
    }

    public int PeriodMs
    {
        get => _periodMs;
        set => SetField(ref _periodMs, value);
    }

    public double Minimum
    {
        get => _minimum;
        set => SetField(ref _minimum, value);
    }

    public double Maximum
    {
        get => _maximum;
        set => SetField(ref _maximum, value);
    }

    public double Step
    {
        get => _step;
        set => SetField(ref _step, value);
    }

    [JsonIgnore]
    public double CurrentValue
    {
        get => _currentValue;
        set => SetField(ref _currentValue, value);
    }

    [JsonIgnore]
    public long LastRunTick
    {
        get => _lastRunTick;
        set => SetField(ref _lastRunTick, value);
    }

    [JsonIgnore]
    public long HitCount
    {
        get => _hitCount;
        set => SetField(ref _hitCount, value);
    }

    [JsonIgnore]
    public DateTimeOffset? LastUpdate
    {
        get => _lastUpdate;
        set
        {
            if (SetField(ref _lastUpdate, value))
            {
                OnPropertyChanged(nameof(LastUpdateDisplay));
            }
        }
    }

    [JsonIgnore]
    public string LastUpdateDisplay => LastUpdate?.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.CurrentCulture) ?? "";

    [JsonIgnore]
    public string TargetDisplay => $"{Area} {RangeDisplay}";

    [JsonIgnore]
    public string RangeDisplay
    {
        get
        {
            var count = Math.Max(1, Count);
            return count == 1
                ? StartAddress.ToString(CultureInfo.InvariantCulture)
                : $"{StartAddress}..{StartAddress + count - 1} ({count})";
        }
    }

    [JsonIgnore]
    public string SignalDisplay => Mode switch
    {
        SimulationMode.Disabled => "Disabled",
        SimulationMode.Toggle => "Toggle 0 / 1",
        SimulationMode.Counter => $"Counter {FormatSimulationNumber(Minimum)}..{FormatSimulationNumber(Maximum)}, step {FormatSimulationNumber(Step)}",
        SimulationMode.Sine => $"Sine {FormatSimulationNumber(Minimum)}..{FormatSimulationNumber(Maximum)}",
        SimulationMode.Random => $"Random {FormatSimulationNumber(Minimum)}..{FormatSimulationNumber(Maximum)}",
        _ => Mode.ToString()
    };

    [JsonIgnore]
    public string PeriodDisplay => $"{PeriodMs:N0} ms";

    public SimulationRule Clone()
    {
        return new SimulationRule
        {
            Enabled = Enabled,
            Area = Area,
            StartAddress = StartAddress,
            Count = Count,
            Mode = Mode,
            PeriodMs = PeriodMs,
            Minimum = Minimum,
            Maximum = Maximum,
            Step = Step
        };
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        OnPropertyChanged(nameof(TargetDisplay));
        OnPropertyChanged(nameof(RangeDisplay));
        OnPropertyChanged(nameof(SignalDisplay));
        OnPropertyChanged(nameof(PeriodDisplay));
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private static string FormatSimulationNumber(double value)
    {
        return value.ToString("G7", CultureInfo.CurrentCulture);
    }
}

