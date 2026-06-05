using System.Globalization;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using ModbusLab.Runtime;
using ModbusLab.Models;

namespace ModbusLab.ViewModels;

public sealed class MemoryRow : INotifyPropertyChanged
{
    private MemoryArea _area;
    private int _offset;
    private int _address;
    private string _classic = "";
    private string _value = "";
    private string _hex = "";
    private string _int16 = "";
    private string _access = "";
    private string _lastAccess = "";
    private bool _bitValue;

    public event PropertyChangedEventHandler? PropertyChanged;

    public MemoryArea Area
    {
        get => _area;
        set => SetField(ref _area, value);
    }

    public int Offset
    {
        get => _offset;
        set => SetField(ref _offset, value);
    }

    public int Address
    {
        get => _address;
        set => SetField(ref _address, value);
    }

    public string Classic
    {
        get => _classic;
        set => SetField(ref _classic, value);
    }

    public string Value
    {
        get => _value;
        set => SetField(ref _value, value);
    }

    public string Hex
    {
        get => _hex;
        set => SetField(ref _hex, value);
    }

    public string Int16
    {
        get => _int16;
        set => SetField(ref _int16, value);
    }

    public string Access
    {
        get => _access;
        set => SetField(ref _access, value);
    }

    public string LastAccess
    {
        get => _lastAccess;
        set => SetField(ref _lastAccess, value);
    }

    public bool BitValue
    {
        get => _bitValue;
        set => SetField(ref _bitValue, value);
    }

    public bool IsBitArea => Area is MemoryArea.Coils or MemoryArea.DiscreteInputs;

    public void UpdateFrom(MemoryRow source)
    {
        Area = source.Area;
        Offset = source.Offset;
        Address = source.Address;
        Classic = source.Classic;
        Value = source.Value;
        Hex = source.Hex;
        Int16 = source.Int16;
        Access = source.Access;
        LastAccess = source.LastAccess;
        BitValue = source.BitValue;
    }

    public static MemoryRow Create(ServerProfile profile, MemoryArea area, int offset, object value, AccessKind access, DateTimeOffset? lastAccessTime)
    {
        var address = profile.AddressBase + offset;
        var lastAccess = lastAccessTime?.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) ?? "";
        var classic = area switch
        {
            MemoryArea.Coils => $"0{offset + 1:0000}",
            MemoryArea.DiscreteInputs => $"1{offset + 1:0000}",
            MemoryArea.InputRegisters => $"3{offset + 1:0000}",
            MemoryArea.HoldingRegisters => $"4{offset + 1:0000}",
            _ => ""
        };

        if (area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            var bit = Convert.ToBoolean(value, CultureInfo.InvariantCulture);
            return new MemoryRow
            {
                Area = area,
                Offset = offset,
                Address = address,
                Classic = profile.ShowClassicAddresses ? classic : "",
                Value = bit ? "True" : "False",
                BitValue = bit,
                Hex = bit ? "0x0001" : "0x0000",
                Int16 = bit ? "1" : "0",
                Access = access.ToString(),
                LastAccess = lastAccess
            };
        }

        var register = Convert.ToUInt16(value, CultureInfo.InvariantCulture);
        return new MemoryRow
        {
            Area = area,
            Offset = offset,
            Address = address,
            Classic = profile.ShowClassicAddresses ? classic : "",
            Value = register.ToString(CultureInfo.InvariantCulture),
            BitValue = (register & 1) != 0,
            Hex = $"0x{register:X4}",
            Int16 = unchecked((short)register).ToString(CultureInfo.InvariantCulture),
            Access = access.ToString(),
            LastAccess = lastAccess
        };
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
