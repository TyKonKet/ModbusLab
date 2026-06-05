namespace ModbusLab.Runtime;
public sealed class ServerMetricsSnapshot
{
    public long Requests { get; set; }
    public long Errors { get; set; }
    public long Exceptions { get; set; }
    public long BytesIn { get; set; }
    public long BytesOut { get; set; }
    public int ActiveClients { get; set; }
    public long TotalConnections { get; set; }
    public double LastLatencyMs { get; set; }
    public double AverageLatencyMs { get; set; }
    public Dictionary<byte, long> FunctionCounts { get; set; } = [];
}

