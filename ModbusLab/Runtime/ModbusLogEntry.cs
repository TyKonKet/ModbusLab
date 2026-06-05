using System.ComponentModel;
using System.Globalization;

namespace ModbusLab.Runtime;
public sealed class ModbusLogEntry : INotifyPropertyChanged
{
    public DateTimeOffset FirstTimestamp { get; set; }
    public DateTimeOffset LastTimestamp { get; set; }
    public string Client { get; set; } = "";
    public byte UnitId { get; set; }
    public byte FunctionCode { get; set; }
    public string Summary { get; set; } = "";
    public string RequestHex { get; set; } = "";
    public string ResponseHex { get; set; } = "";
    public bool IsError { get; set; }
    public long Count { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Key => $"{FirstTimestamp:O}|{Client}|{UnitId}|{FunctionCode}|{Summary}";
    public string FirstSeen => FirstTimestamp.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.CurrentCulture);
    public string LastSeen => LastTimestamp.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.CurrentCulture);
    public string Function => ModbusTcpServer.DescribeFunction(FunctionCode);
    public string Operation => FunctionCode switch
    {
        1 or 2 or 3 or 4 => "Read",
        5 or 6 or 15 or 16 or 22 => "Write",
        23 => "Read/write",
        _ => "Unknown"
    };

    public string Result => IsError ? "Error" : "OK";
    public string RequestBytes => FormatHexByteCount(RequestHex);
    public string ResponseBytes => string.IsNullOrWhiteSpace(ResponseHex) ? "n/a" : FormatHexByteCount(ResponseHex);

    public ModbusLogEntry Clone()
    {
        return (ModbusLogEntry)MemberwiseClone();
    }

    public void UpdateFrom(ModbusLogEntry source)
    {
        FirstTimestamp = source.FirstTimestamp;
        LastTimestamp = source.LastTimestamp;
        Client = source.Client;
        UnitId = source.UnitId;
        FunctionCode = source.FunctionCode;
        Summary = source.Summary;
        RequestHex = source.RequestHex;
        ResponseHex = source.ResponseHex;
        IsError = source.IsError;
        Count = source.Count;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
    }

    private static string FormatHexByteCount(string hex)
    {
        var count = hex.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        return count == 1 ? "1 B" : $"{count:N0} B";
    }
}

