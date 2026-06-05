using System.Net.Sockets;

namespace ModbusLab.Runtime;
public sealed class ClientRuntime
{
    private long _requests;
    private long _errors;
    private long _bytesIn;
    private long _bytesOut;
    private long _lastLatencyTicks;
    private long _totalLatencyTicks;

    public ClientRuntime(string key, TcpClient tcpClient)
    {
        Key = key;
        TcpClient = tcpClient;
        ConnectedAt = DateTimeOffset.Now;
        LastSeenAt = ConnectedAt;
    }

    public string Key { get; }
    public TcpClient TcpClient { get; }
    public CancellationTokenSource Cancellation { get; } = new();
    public bool Active { get; set; } = true;
    public DateTimeOffset ConnectedAt { get; }
    public DateTimeOffset LastSeenAt { get; private set; }
    public DateTimeOffset? DisconnectedAt { get; set; }
    public string LastSummary { get; set; } = "";

    public void AddBytesIn(int count) => Interlocked.Add(ref _bytesIn, count);
    public void AddBytesOut(int count) => Interlocked.Add(ref _bytesOut, count);

    public void AddRequest(string summary, bool error, TimeSpan latency)
    {
        Interlocked.Increment(ref _requests);
        if (error)
        {
            Interlocked.Increment(ref _errors);
        }

        Interlocked.Exchange(ref _lastLatencyTicks, latency.Ticks);
        Interlocked.Add(ref _totalLatencyTicks, latency.Ticks);
        LastSeenAt = DateTimeOffset.Now;
        LastSummary = summary;
    }

    public void Close()
    {
        Active = false;
        Cancellation.Cancel();
        try
        {
            TcpClient.Close();
        }
        catch
        {
        }
    }

    public ClientSnapshot ToSnapshot()
    {
        var requests = Interlocked.Read(ref _requests);
        var totalLatency = Interlocked.Read(ref _totalLatencyTicks);
        return new ClientSnapshot
        {
            Key = Key,
            Active = Active,
            ConnectedAt = ConnectedAt,
            LastSeenAt = LastSeenAt,
            DisconnectedAt = DisconnectedAt,
            Requests = requests,
            Errors = Interlocked.Read(ref _errors),
            BytesIn = Interlocked.Read(ref _bytesIn),
            BytesOut = Interlocked.Read(ref _bytesOut),
            LastLatencyMs = Interlocked.Read(ref _lastLatencyTicks) / (double)TimeSpan.TicksPerMillisecond,
            AverageLatencyMs = requests == 0 ? 0 : totalLatency / (double)requests / TimeSpan.TicksPerMillisecond,
            LastSummary = LastSummary
        };
    }
}

