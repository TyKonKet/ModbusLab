using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ModbusLab.Models;
public sealed class WatchItem : INotifyPropertyChanged
{
    private bool _enabled = true;
    private string _name = "Watch";
    private MemoryArea _area = MemoryArea.HoldingRegisters;
    private int _address;
    private string _dataType = WatchDataTypes.UInt16;
    private int _count = 1;
    private string _stringFormat = WatchStringFormats.AsciiTwoCharsPerRegister;
    private string _displayValue = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool Enabled
    {
        get => _enabled;
        set => SetField(ref _enabled, value);
    }

    public string Name
    {
        get => _name;
        set => SetField(ref _name, string.IsNullOrWhiteSpace(value) ? "Watch" : value);
    }

    public MemoryArea Area
    {
        get => _area;
        set
        {
            if (!SetField(ref _area, value))
            {
                return;
            }

            DataType = WatchDataTypes.NormalizeForArea(_area, _dataType);
            OnPropertyChanged(nameof(AvailableDataTypes));
        }
    }

    public int Address
    {
        get => _address;
        set => SetField(ref _address, value);
    }

    public string DataType
    {
        get => _dataType;
        set
        {
            if (!SetField(ref _dataType, WatchDataTypes.NormalizeForArea(_area, value)))
            {
                return;
            }

            NormalizeCountForType();
            OnPropertyChanged(nameof(StringFormatDisplay));
            OnPropertyChanged(nameof(IsStringType));
            OnPropertyChanged(nameof(IsBoolType));
            OnPropertyChanged(nameof(DisplayBoolValue));
        }
    }

    public int Count
    {
        get => _count;
        set => SetField(ref _count, value);
    }

    public string StringFormat
    {
        get => _stringFormat;
        set
        {
            if (SetField(ref _stringFormat, WatchStringFormats.Normalize(value)))
            {
                OnPropertyChanged(nameof(StringFormatDisplay));
            }
        }
    }

    [JsonIgnore]
    public string DisplayValue
    {
        get => _displayValue;
        set
        {
            if (SetField(ref _displayValue, value ?? ""))
            {
                OnPropertyChanged(nameof(DisplayBoolValue));
            }
        }
    }

    [JsonIgnore]
    public IReadOnlyList<string> AvailableDataTypes => WatchDataTypes.ForArea(Area);

    [JsonIgnore]
    public static IReadOnlyList<MemoryArea> AvailableAreas => WatchDataTypes.Areas;

    [JsonIgnore]
    public string StringFormatDisplay => DataType == WatchDataTypes.String ? StringFormat : "";

    [JsonIgnore]
    public bool IsStringType => DataType == WatchDataTypes.String;

    [JsonIgnore]
    public bool IsBoolType => DataType == WatchDataTypes.Bool;

    [JsonIgnore]
    public bool? DisplayBoolValue
    {
        get => bool.TryParse(DisplayValue, out var value) ? value : null;
        set
        {
            if (value.HasValue)
            {
                DisplayValue = value.Value ? "True" : "False";
            }
        }
    }

    public WatchItem Clone()
    {
        return new WatchItem
        {
            Enabled = Enabled,
            Name = Name,
            Area = Area,
            Address = Address,
            DataType = DataType,
            Count = Count,
            StringFormat = StringFormat
        };
    }

    private void NormalizeCountForType()
    {
        Count = WatchDataTypes.IsVariableCount(DataType)
            ? Math.Clamp(Count, 1, 125)
            : WatchDataTypes.RegisterCount(DataType);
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
}

