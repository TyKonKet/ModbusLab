using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ModbusLab.Models;
public sealed class FaultRule : INotifyPropertyChanged
{
    private bool _enabled = true;
    private string _name = "Rule";
    private int _functionCode;
    private int _startAddress;
    private int _endAddress = 9999;
    private int _delayMs;
    private int _exceptionCode;
    private bool _dropConnection;
    private long _hitCount;
    private DateTimeOffset? _lastHit;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool Enabled
    {
        get => _enabled;
        set => SetField(ref _enabled, value);
    }

    public string Name
    {
        get => _name;
        set => SetField(ref _name, string.IsNullOrWhiteSpace(value) ? "Rule" : value);
    }

    public int FunctionCode
    {
        get => _functionCode;
        set => SetField(ref _functionCode, value);
    }

    public int StartAddress
    {
        get => _startAddress;
        set => SetField(ref _startAddress, value);
    }

    public int EndAddress
    {
        get => _endAddress;
        set => SetField(ref _endAddress, value);
    }

    public int DelayMs
    {
        get => _delayMs;
        set => SetField(ref _delayMs, value);
    }

    public int ExceptionCode
    {
        get => _exceptionCode;
        set => SetField(ref _exceptionCode, value);
    }

    public bool DropConnection
    {
        get => _dropConnection;
        set => SetField(ref _dropConnection, value);
    }

    [JsonIgnore]
    public long HitCount
    {
        get => _hitCount;
        set => SetField(ref _hitCount, value);
    }

    [JsonIgnore]
    public DateTimeOffset? LastHit
    {
        get => _lastHit;
        set
        {
            if (SetField(ref _lastHit, value))
            {
                OnPropertyChanged(nameof(LastHitDisplay));
            }
        }
    }

    [JsonIgnore]
    public string FunctionDisplay => FunctionCode <= 0
        ? "Any function"
        : $"{FunctionCode:00} {FormatFunctionName(FunctionCode)}";

    [JsonIgnore]
    public string RangeDisplay => StartAddress == EndAddress
        ? StartAddress.ToString(CultureInfo.InvariantCulture)
        : $"{StartAddress}..{EndAddress}";

    [JsonIgnore]
    public string EffectDisplay
    {
        get
        {
            var parts = new List<string>();
            if (DelayMs > 0)
            {
                parts.Add($"{DelayMs:N0} ms");
            }

            if (DropConnection)
            {
                parts.Add("Drop connection");
            }
            else if (ExceptionCode > 0)
            {
                parts.Add($"Exception {ExceptionCode:00}");
            }
            else if (DelayMs == 0)
            {
                parts.Add("Match only");
            }

            return string.Join(", ", parts);
        }
    }

    [JsonIgnore]
    public string LastHitDisplay => LastHit?.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.CurrentCulture) ?? "";

    public FaultRule Clone()
    {
        return new FaultRule
        {
            Enabled = Enabled,
            Name = Name,
            FunctionCode = FunctionCode,
            StartAddress = StartAddress,
            EndAddress = EndAddress,
            DelayMs = DelayMs,
            ExceptionCode = ExceptionCode,
            DropConnection = DropConnection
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
        OnPropertyChanged(nameof(FunctionDisplay));
        OnPropertyChanged(nameof(RangeDisplay));
        OnPropertyChanged(nameof(EffectDisplay));
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private static string FormatFunctionName(int functionCode)
    {
        return functionCode switch
        {
            1 => "Read Coils",
            2 => "Read Discrete Inputs",
            3 => "Read Holding Registers",
            4 => "Read Input Registers",
            5 => "Write Single Coil",
            6 => "Write Single Register",
            15 => "Write Multiple Coils",
            16 => "Write Multiple Registers",
            23 => "Read/Write Multiple Registers",
            _ => "Custom function"
        };
    }
}

