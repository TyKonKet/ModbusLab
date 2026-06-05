using ModbusLab.Models;
using ModbusLab.Runtime;
using System.ComponentModel;

namespace ModbusLab.ViewModels;

public sealed class FunctionCountRow : INotifyPropertyChanged
{
    public byte FunctionCode { get; set; }
    public string Function { get; set; } = "";
    public string Operation { get; set; } = "";
    public long Requests { get; set; }
    public double ShareValue { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Share => $"{ShareValue:P1}";
    public string Key => FunctionCode.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public void UpdateFrom(FunctionCountRow source)
    {
        FunctionCode = source.FunctionCode;
        Function = source.Function;
        Operation = source.Operation;
        Requests = source.Requests;
        ShareValue = source.ShareValue;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
    }

    public static FunctionCountRow Create(byte functionCode, long requests, long totalRequests)
    {
        return new FunctionCountRow
        {
            FunctionCode = functionCode,
            Function = ModbusTcpServer.DescribeFunction(functionCode),
            Operation = DescribeOperation(functionCode),
            Requests = requests,
            ShareValue = totalRequests <= 0 ? 0 : requests / (double)totalRequests
        };
    }

    private static string DescribeOperation(byte functionCode)
    {
        return functionCode switch
        {
            1 or 2 or 3 or 4 => "Read",
            5 or 6 or 15 or 16 or 22 => "Write",
            23 => "Read/write",
            _ => "Unknown"
        };
    }
}

public sealed record LiveViewSnapshot(
    ServerRuntime? Runtime,
    ServerMetricsSnapshot? Metrics,
    double Rps,
    double InRate,
    double OutRate,
    IReadOnlyList<FunctionCountRow> FunctionCounts,
    IReadOnlyList<ClientSnapshot> Clients,
    IReadOnlyList<BlockAccessSnapshot> Blocks,
    IReadOnlyList<ModbusLogEntry> Logs,
    IReadOnlyList<SimulationRule> SimulationRules,
    IReadOnlyList<FaultRule> FaultRules);

internal sealed record LastMetricSample(Guid ProfileId, DateTimeOffset Timestamp, long Requests, long BytesIn, long BytesOut);
internal sealed record ClientRateSample(DateTimeOffset Timestamp, long Requests, long BytesIn, long BytesOut);
