using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ModbusLab.Models;
public sealed class WriteReactionRule : INotifyPropertyChanged
{
    private bool _enabled = true;
    private string _name = "Reaction";
    private WriteReactionEndpointKind _triggerKind = WriteReactionEndpointKind.Address;
    private MemoryArea _triggerArea = MemoryArea.HoldingRegisters;
    private int _triggerAddress;
    private string _triggerWatchName = "";
    private string _matchValue = "";
    private WriteReactionMatchOperator _matchOperator = WriteReactionMatchOperator.Equals;
    private WriteReactionAction _action = WriteReactionAction.ResetTrigger;
    private WriteReactionEndpointKind _targetKind = WriteReactionEndpointKind.Address;
    private MemoryArea _targetArea = MemoryArea.HoldingRegisters;
    private int _targetAddress;
    private string _targetWatchName = "";
    private string _value = "0";
    private int _delayMs;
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
        set => SetField(ref _name, value);
    }

    public WriteReactionEndpointKind TriggerKind
    {
        get => _triggerKind;
        set
        {
            if (SetField(ref _triggerKind, value))
            {
                OnPropertyChanged(nameof(Trigger));
            }
        }
    }

    public MemoryArea TriggerArea
    {
        get => _triggerArea;
        set
        {
            if (SetField(ref _triggerArea, value))
            {
                OnPropertyChanged(nameof(Trigger));
            }
        }
    }

    public int TriggerAddress
    {
        get => _triggerAddress;
        set
        {
            if (SetField(ref _triggerAddress, value))
            {
                OnPropertyChanged(nameof(Trigger));
            }
        }
    }

    public string TriggerWatchName
    {
        get => _triggerWatchName;
        set
        {
            if (SetField(ref _triggerWatchName, value ?? ""))
            {
                OnPropertyChanged(nameof(Trigger));
            }
        }
    }

    public string MatchValue
    {
        get => _matchValue;
        set
        {
            if (SetField(ref _matchValue, value))
            {
                OnPropertyChanged(nameof(MatchDescription));
            }
        }
    }

    public WriteReactionMatchOperator MatchOperator
    {
        get => _matchOperator;
        set
        {
            if (SetField(ref _matchOperator, value))
            {
                OnPropertyChanged(nameof(MatchDescription));
            }
        }
    }

    public WriteReactionAction Action
    {
        get => _action;
        set
        {
            if (SetField(ref _action, value))
            {
                OnPropertyChanged(nameof(Target));
            }
        }
    }

    public WriteReactionEndpointKind TargetKind
    {
        get => _targetKind;
        set
        {
            if (SetField(ref _targetKind, value))
            {
                OnPropertyChanged(nameof(Target));
            }
        }
    }

    public MemoryArea TargetArea
    {
        get => _targetArea;
        set
        {
            if (SetField(ref _targetArea, value))
            {
                OnPropertyChanged(nameof(Target));
            }
        }
    }

    public int TargetAddress
    {
        get => _targetAddress;
        set
        {
            if (SetField(ref _targetAddress, value))
            {
                OnPropertyChanged(nameof(Target));
            }
        }
    }

    public string TargetWatchName
    {
        get => _targetWatchName;
        set
        {
            if (SetField(ref _targetWatchName, value ?? ""))
            {
                OnPropertyChanged(nameof(Target));
            }
        }
    }

    public string Value
    {
        get => _value;
        set => SetField(ref _value, value);
    }

    public int DelayMs
    {
        get => _delayMs;
        set => SetField(ref _delayMs, value);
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
    public string Trigger => TriggerKind == WriteReactionEndpointKind.Watch
        ? $"Watch {FormatWatchName(TriggerWatchName)}"
        : $"{TriggerArea} {TriggerAddress}";

    [JsonIgnore]
    public string Target => Action == WriteReactionAction.ResetTrigger
        ? "Trigger"
        : TargetKind == WriteReactionEndpointKind.Watch
            ? $"Watch {FormatWatchName(TargetWatchName)}"
            : $"{TargetArea} {TargetAddress}";

    [JsonIgnore]
    public string MatchDescription => string.IsNullOrWhiteSpace(MatchValue)
        ? "Any"
        : $"{FormatMatchOperator(MatchOperator)} {FormatMatchValue(MatchValue)}";

    [JsonIgnore]
    public string LastHitDisplay => LastHit?.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.CurrentCulture) ?? "";

    public WriteReactionRule Clone()
    {
        return new WriteReactionRule
        {
            Enabled = Enabled,
            Name = Name,
            TriggerKind = TriggerKind,
            TriggerArea = TriggerArea,
            TriggerAddress = TriggerAddress,
            TriggerWatchName = TriggerWatchName,
            MatchValue = MatchValue,
            MatchOperator = MatchOperator,
            Action = Action,
            TargetKind = TargetKind,
            TargetArea = TargetArea,
            TargetAddress = TargetAddress,
            TargetWatchName = TargetWatchName,
            Value = Value,
            DelayMs = DelayMs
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
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private static string FormatMatchOperator(WriteReactionMatchOperator matchOperator)
    {
        return matchOperator switch
        {
            WriteReactionMatchOperator.NotEquals => "!=",
            WriteReactionMatchOperator.GreaterThan => ">",
            WriteReactionMatchOperator.GreaterOrEqual => ">=",
            WriteReactionMatchOperator.LessThan => "<",
            WriteReactionMatchOperator.LessOrEqual => "<=",
            _ => "="
        };
    }

    private static string FormatMatchValue(string value)
    {
        if (value.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            return "ON";
        }

        if (value.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            return "OFF";
        }

        return value;
    }

    private static string FormatWatchName(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "(none)" : value;
    }
}

