using ModbusLab.Models;

namespace ModbusLab.Runtime;
public sealed class BlockAccessRuntime
{
    private readonly Lock _sync = new();
    private long _count;
    private long _bytes;
    private double _minIntervalMs;
    private double _maxIntervalMs;
    private double _totalIntervalMs;
    private long _intervalCount;

    public BlockAccessRuntime(string client, MemoryArea area, string access, byte functionCode, int startAddress, int count)
    {
        Client = client;
        Area = area;
        Access = access;
        FunctionCode = functionCode;
        StartAddress = startAddress;
        Count = count;
        FirstSeenAt = DateTimeOffset.Now;
        LastSeenAt = FirstSeenAt;
    }

    public string Client { get; }
    public MemoryArea Area { get; }
    public string Access { get; }
    public byte FunctionCode { get; }
    public int StartAddress { get; }
    public int Count { get; }
    public DateTimeOffset FirstSeenAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }

    public void Record(int bytes)
    {
        lock (_sync)
        {
            var now = DateTimeOffset.Now;
            if (_count > 0)
            {
                var interval = (now - LastSeenAt).TotalMilliseconds;
                _minIntervalMs = _intervalCount == 0 ? interval : Math.Min(_minIntervalMs, interval);
                _maxIntervalMs = Math.Max(_maxIntervalMs, interval);
                _totalIntervalMs += interval;
                _intervalCount++;
            }

            LastSeenAt = now;
            _count++;
            _bytes += bytes;
        }
    }

    public BlockAccessSnapshot ToSnapshot()
    {
        lock (_sync)
        {
            return new BlockAccessSnapshot
            {
                Client = Client,
                Area = Area,
                Access = Access,
                FunctionCode = FunctionCode,
                StartAddress = StartAddress,
                Count = Count,
                FirstSeenAt = FirstSeenAt,
                LastSeenAt = LastSeenAt,
                Requests = _count,
                Bytes = _bytes,
                AverageIntervalMs = _intervalCount == 0 ? 0 : _totalIntervalMs / _intervalCount,
                MinIntervalMs = _intervalCount == 0 ? 0 : _minIntervalMs,
                MaxIntervalMs = _intervalCount == 0 ? 0 : _maxIntervalMs
            };
        }
    }
}

