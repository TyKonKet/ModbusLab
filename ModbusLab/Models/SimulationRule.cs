using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ModbusLab.Models;
public sealed class SimulationRule : INotifyPropertyChanged
{
    private bool _enabled = true;
    private SimulationTargetKind _targetKind = SimulationTargetKind.Address;
    private string _targetWatchName = "";
    private MemoryArea _area = MemoryArea.HoldingRegisters;
    private int _startAddress;
    private int _count = 1;
    private SimulationMode _mode = SimulationMode.Counter;
    private int _periodMs = 1000;
    private double _minimum;
    private double _maximum = 100;
    private double _step = 1;
    private double _baseValue;
    private double _noiseAmplitude = 1;
    private double _dutyCyclePercent = 50;
    private int _pulseWidthMs = 100;
    private int _initialDelayMs;
    private int _durationMs;
    private long _maxHits;
    private int _phaseOffsetMs;
    private int _jitterMs;
    private double _currentValue;
    private int _currentDirection = 1;
    private long _startedTick;
    private long _lastRunTick;
    private long _nextRunTick;
    private long _hitCount;
    private DateTimeOffset? _lastUpdate;
    private string _lastValueDisplay = "";
    private string _lastError = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool Enabled
    {
        get => _enabled;
        set => SetField(ref _enabled, value);
    }

    public SimulationTargetKind TargetKind
    {
        get => _targetKind;
        set => SetField(ref _targetKind, value);
    }

    public string TargetWatchName
    {
        get => _targetWatchName;
        set => SetField(ref _targetWatchName, value ?? "");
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

    public double BaseValue
    {
        get => _baseValue;
        set => SetField(ref _baseValue, value);
    }

    public double NoiseAmplitude
    {
        get => _noiseAmplitude;
        set => SetField(ref _noiseAmplitude, value);
    }

    public double DutyCyclePercent
    {
        get => _dutyCyclePercent;
        set => SetField(ref _dutyCyclePercent, value);
    }

    public int PulseWidthMs
    {
        get => _pulseWidthMs;
        set => SetField(ref _pulseWidthMs, value);
    }

    public int InitialDelayMs
    {
        get => _initialDelayMs;
        set => SetField(ref _initialDelayMs, value);
    }

    public int DurationMs
    {
        get => _durationMs;
        set => SetField(ref _durationMs, value);
    }

    public long MaxHits
    {
        get => _maxHits;
        set => SetField(ref _maxHits, value);
    }

    public int PhaseOffsetMs
    {
        get => _phaseOffsetMs;
        set => SetField(ref _phaseOffsetMs, value);
    }

    public int JitterMs
    {
        get => _jitterMs;
        set => SetField(ref _jitterMs, value);
    }

    [JsonIgnore]
    public double CurrentValue
    {
        get => _currentValue;
        set => SetField(ref _currentValue, value);
    }

    [JsonIgnore]
    public int CurrentDirection
    {
        get => _currentDirection;
        set => SetField(ref _currentDirection, value == 0 ? 1 : Math.Sign(value));
    }

    [JsonIgnore]
    public long StartedTick
    {
        get => _startedTick;
        set => SetField(ref _startedTick, value);
    }

    [JsonIgnore]
    public long LastRunTick
    {
        get => _lastRunTick;
        set => SetField(ref _lastRunTick, value);
    }

    [JsonIgnore]
    public long NextRunTick
    {
        get => _nextRunTick;
        set => SetField(ref _nextRunTick, value);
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
    public string LastValueDisplay
    {
        get => _lastValueDisplay;
        set => SetField(ref _lastValueDisplay, value ?? "");
    }

    [JsonIgnore]
    public string LastError
    {
        get => _lastError;
        set
        {
            if (SetField(ref _lastError, value ?? ""))
            {
                OnPropertyChanged(nameof(LastErrorDisplay));
            }
        }
    }

    [JsonIgnore]
    public string LastErrorDisplay => string.IsNullOrWhiteSpace(LastError) ? "" : LastError;

    [JsonIgnore]
    public string TargetDisplay => TargetKind == SimulationTargetKind.Watch
        ? string.IsNullOrWhiteSpace(TargetWatchName) ? "Watch <none>" : $"Watch {TargetWatchName}"
        : $"{Area} {RangeDisplay}";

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
        SimulationMode.Constant => $"Constant {FormatSimulationNumber(Minimum)}",
        SimulationMode.Ramp => $"Ramp {FormatSimulationNumber(Minimum)}..{FormatSimulationNumber(Maximum)}",
        SimulationMode.SquareWave => $"Square {FormatSimulationNumber(Minimum)} / {FormatSimulationNumber(Maximum)}",
        SimulationMode.Pulse => $"Pulse {FormatSimulationNumber(Minimum)} / {FormatSimulationNumber(Maximum)}",
        SimulationMode.Sawtooth => $"Sawtooth {FormatSimulationNumber(Minimum)}..{FormatSimulationNumber(Maximum)}",
        SimulationMode.Noise => $"Noise {FormatSimulationNumber(BaseValue)} +/- {FormatSimulationNumber(NoiseAmplitude)}",
        _ => Mode.ToString()
    };

    [JsonIgnore]
    public string PeriodDisplay => $"{PeriodMs:N0} ms";

    public SimulationRule Clone()
    {
        return new SimulationRule
        {
            Enabled = Enabled,
            TargetKind = TargetKind,
            TargetWatchName = TargetWatchName,
            Area = Area,
            StartAddress = StartAddress,
            Count = Count,
            Mode = Mode,
            PeriodMs = PeriodMs,
            Minimum = Minimum,
            Maximum = Maximum,
            Step = Step,
            BaseValue = BaseValue,
            NoiseAmplitude = NoiseAmplitude,
            DutyCyclePercent = DutyCyclePercent,
            PulseWidthMs = PulseWidthMs,
            InitialDelayMs = InitialDelayMs,
            DurationMs = DurationMs,
            MaxHits = MaxHits,
            PhaseOffsetMs = PhaseOffsetMs,
            JitterMs = JitterMs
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

