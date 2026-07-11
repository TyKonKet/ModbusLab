using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ModbusLab.Models;
public sealed class WatchItem : INotifyPropertyChanged, IEditableObject
{
    private bool _enabled = true;
    private string _name = "Watch";
    private MemoryArea _area = MemoryArea.HoldingRegisters;
    private int _address;
    private string _dataType = WatchDataTypes.UInt16;
    private int _count = 1;
    private string _stringFormat = WatchStringFormats.AsciiTwoCharsPerRegister;
    private string _displayValue = "";
    private WatchItem? _editBackup;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool Enabled
    {
        get => _enabled;
        set => SetField(ref _enabled, value);
    }

    public string Name
    {
        get => _name;
        set => SetField(ref _name, value ?? "");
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
            if (!SetField(ref _dataType, value ?? ""))
            {
                return;
            }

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
            if (SetField(ref _stringFormat, value ?? ""))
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

    public void BeginEdit()
    {
        _editBackup ??= Clone();
    }

    public void CancelEdit()
    {
        if (_editBackup is not { } backup)
        {
            return;
        }

        _editBackup = null;
        Enabled = backup.Enabled;
        Name = backup.Name;
        Area = backup.Area;
        Address = backup.Address;
        DataType = backup.DataType;
        Count = backup.Count;
        StringFormat = backup.StringFormat;
    }

    public void EndEdit()
    {
        _editBackup = null;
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

