using ModbusLab.Models;
using System.ComponentModel;
using System.Globalization;

namespace ModbusLab.Runtime;
public sealed class BlockAccessSnapshot : INotifyPropertyChanged
{
    public string Client { get; set; } = "";
    public MemoryArea Area { get; set; }
    public string Access { get; set; } = "";
    public byte FunctionCode { get; set; }
    public int StartAddress { get; set; }
    public int Count { get; set; }
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public long Requests { get; set; }
    public long Bytes { get; set; }
    public double AverageIntervalMs { get; set; }
    public double MinIntervalMs { get; set; }
    public double MaxIntervalMs { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Key => $"{Client}|{Area}|{Access}|{FunctionCode}|{StartAddress}|{Count}";
    public int EndAddress => StartAddress + Math.Max(0, Count - 1);
    public string Range => Count <= 1 ? StartAddress.ToString(CultureInfo.InvariantCulture) : $"{StartAddress}..{EndAddress}";
    public string BytesDisplay => FormatBytes(Bytes);
    public string AvgInterval => FormatInterval(AverageIntervalMs);
    public string MinInterval => FormatInterval(MinIntervalMs);
    public string MaxInterval => FormatInterval(MaxIntervalMs);
    public string FirstSeen => FormatTimestamp(FirstSeenAt);
    public string LastSeen => FormatTimestamp(LastSeenAt);

    public void UpdateFrom(BlockAccessSnapshot source)
    {
        Client = source.Client;
        Area = source.Area;
        Access = source.Access;
        FunctionCode = source.FunctionCode;
        StartAddress = source.StartAddress;
        Count = source.Count;
        FirstSeenAt = source.FirstSeenAt;
        LastSeenAt = source.LastSeenAt;
        Requests = source.Requests;
        Bytes = source.Bytes;
        AverageIntervalMs = source.AverageIntervalMs;
        MinIntervalMs = source.MinIntervalMs;
        MaxIntervalMs = source.MaxIntervalMs;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
    }

    private static string FormatTimestamp(DateTimeOffset value)
    {
        return value.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.CurrentCulture);
    }

    private static string FormatInterval(double value)
    {
        return value <= 0 ? "" : $"{value:N1} ms";
    }

    private static string FormatBytes(double bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        var value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value:N1} {units[unit]}";
    }
}

