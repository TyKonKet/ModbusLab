using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace ModbusLab.Runtime;
public sealed class ClientSnapshot : INotifyPropertyChanged
{
    private string _key = "";
    private bool _active;
    private DateTimeOffset _connectedAt;
    private DateTimeOffset _lastSeenAt;
    private DateTimeOffset? _disconnectedAt;
    private long _requests;
    private long _errors;
    private long _bytesIn;
    private long _bytesOut;
    private double _rps;
    private double _inRateBytes;
    private double _outRateBytes;
    private double _lastLatencyMs;
    private double _averageLatencyMs;
    private string _lastSummary = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Key
    {
        get => _key;
        set => SetField(ref _key, value);
    }

    public bool Active
    {
        get => _active;
        set => SetField(ref _active, value);
    }

    public DateTimeOffset ConnectedAt
    {
        get => _connectedAt;
        set
        {
            if (SetField(ref _connectedAt, value))
            {
                OnPropertyChanged(nameof(Connected));
            }
        }
    }

    public DateTimeOffset LastSeenAt
    {
        get => _lastSeenAt;
        set
        {
            if (SetField(ref _lastSeenAt, value))
            {
                OnPropertyChanged(nameof(LastSeen));
            }
        }
    }

    public DateTimeOffset? DisconnectedAt
    {
        get => _disconnectedAt;
        set
        {
            if (SetField(ref _disconnectedAt, value))
            {
                OnPropertyChanged(nameof(Disconnected));
            }
        }
    }

    public long Requests
    {
        get => _requests;
        set => SetField(ref _requests, value);
    }

    public long Errors
    {
        get => _errors;
        set => SetField(ref _errors, value);
    }

    public long BytesIn
    {
        get => _bytesIn;
        set
        {
            if (SetField(ref _bytesIn, value))
            {
                OnPropertyChanged(nameof(In));
            }
        }
    }

    public long BytesOut
    {
        get => _bytesOut;
        set
        {
            if (SetField(ref _bytesOut, value))
            {
                OnPropertyChanged(nameof(Out));
            }
        }
    }

    public double Rps
    {
        get => _rps;
        set
        {
            if (SetField(ref _rps, value))
            {
                OnPropertyChanged(nameof(RpsDisplay));
            }
        }
    }

    public double InRateBytes
    {
        get => _inRateBytes;
        set
        {
            if (SetField(ref _inRateBytes, value))
            {
                OnPropertyChanged(nameof(InRate));
            }
        }
    }

    public double OutRateBytes
    {
        get => _outRateBytes;
        set
        {
            if (SetField(ref _outRateBytes, value))
            {
                OnPropertyChanged(nameof(OutRate));
            }
        }
    }

    public double LastLatencyMs
    {
        get => _lastLatencyMs;
        set
        {
            if (SetField(ref _lastLatencyMs, value))
            {
                OnPropertyChanged(nameof(LastLatency));
            }
        }
    }

    public double AverageLatencyMs
    {
        get => _averageLatencyMs;
        set
        {
            if (SetField(ref _averageLatencyMs, value))
            {
                OnPropertyChanged(nameof(AvgLatency));
            }
        }
    }

    public string LastSummary
    {
        get => _lastSummary;
        set => SetField(ref _lastSummary, value);
    }

    public string Connected => FormatTimestamp(ConnectedAt);
    public string LastSeen => FormatTimestamp(LastSeenAt);
    public string Disconnected => DisconnectedAt.HasValue ? FormatTimestamp(DisconnectedAt.Value) : "";
    public string RpsDisplay => Rps.ToString("N1", CultureInfo.CurrentCulture);
    public string In => FormatBytes(BytesIn);
    public string Out => FormatBytes(BytesOut);
    public string InRate => $"{FormatBytes(InRateBytes)}/s";
    public string OutRate => $"{FormatBytes(OutRateBytes)}/s";
    public string LastLatency => FormatLatency(LastLatencyMs);
    public string AvgLatency => FormatLatency(AverageLatencyMs);

    public void UpdateFrom(ClientSnapshot source)
    {
        Key = source.Key;
        Active = source.Active;
        ConnectedAt = source.ConnectedAt;
        LastSeenAt = source.LastSeenAt;
        DisconnectedAt = source.DisconnectedAt;
        Requests = source.Requests;
        Errors = source.Errors;
        BytesIn = source.BytesIn;
        BytesOut = source.BytesOut;
        Rps = source.Rps;
        InRateBytes = source.InRateBytes;
        OutRateBytes = source.OutRateBytes;
        LastLatencyMs = source.LastLatencyMs;
        AverageLatencyMs = source.AverageLatencyMs;
        LastSummary = source.LastSummary;
    }

    private static string FormatTimestamp(DateTimeOffset value)
    {
        return value.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);
    }

    private static string FormatLatency(double value)
    {
        return value <= 0 ? "" : $"{value:N2} ms";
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

