using System.Text.Json.Serialization;

namespace ModbusLab.Models;
public sealed class ServerProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Server";
    public string BindAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 502;
    public int? UnitId { get; set; }
    public int AddressBase { get; set; }
    public bool ShowClassicAddresses { get; set; }
    public ByteOrderMode ByteOrder { get; set; } = ByteOrderMode.BigEndian;
    public WordOrderMode WordOrder { get; set; } = WordOrderMode.HighWordFirst;
    public ModbusWriteMode WriteMode { get; set; } = ModbusWriteMode.Normal;
    public WriteReactionTriggerScope ReactionTriggerScope { get; set; } = WriteReactionTriggerScope.ClientWritesOnly;
    public int ResponseDelayMs { get; set; }
    public int MaxRequestsPerSecond { get; set; }
    public int LogCapacity { get; set; } = 500;
    public bool WasRunningOnShutdown { get; set; }
    public StartupMemoryMode StartupMemoryMode { get; set; } = StartupMemoryMode.KeepLastState;
    public MemoryImage Memory { get; set; } = MemoryImage.CreateDefault();
    public MemoryImage? StartupSnapshot { get; set; }
    public List<SimulationRule> SimulationRules { get; set; } = [];
    public List<FaultRule> FaultRules { get; set; } = [];
    public List<WriteReactionRule> WriteReactionRules { get; set; } = [];
    public List<WatchItem> WatchItems { get; set; } = [];

    [JsonIgnore]
    public string Endpoint => $"{BindAddress}:{Port}";

    public static ServerProfile CreateDefault(string name, string bindAddress, int port)
    {
        return new ServerProfile
        {
            Name = name,
            BindAddress = bindAddress,
            Port = port,
            UnitId = null,
            AddressBase = 0,
            ShowClassicAddresses = false,
            ByteOrder = ByteOrderMode.BigEndian,
            WordOrder = WordOrderMode.HighWordFirst,
            WriteMode = ModbusWriteMode.Normal,
            ReactionTriggerScope = WriteReactionTriggerScope.ClientWritesOnly,
            Memory = MemoryImage.CreateDefault()
        };
    }

    public ServerProfile CloneAs(string name, int port)
    {
        var clone = new ServerProfile
        {
            Id = Guid.NewGuid(),
            Name = name,
            BindAddress = BindAddress,
            Port = port,
            UnitId = UnitId,
            AddressBase = AddressBase,
            ShowClassicAddresses = ShowClassicAddresses,
            ByteOrder = ByteOrder,
            WordOrder = WordOrder,
            WriteMode = WriteMode,
            ReactionTriggerScope = ReactionTriggerScope,
            ResponseDelayMs = ResponseDelayMs,
            MaxRequestsPerSecond = MaxRequestsPerSecond,
            LogCapacity = LogCapacity,
            WasRunningOnShutdown = WasRunningOnShutdown,
            StartupMemoryMode = StartupMemoryMode,
            Memory = Memory.Clone(),
            StartupSnapshot = StartupSnapshot?.Clone(),
            SimulationRules = [.. SimulationRules.Select(x => x.Clone())],
            FaultRules = [.. FaultRules.Select(x => x.Clone())],
            WriteReactionRules = [.. WriteReactionRules.Select(x => x.Clone())],
            WatchItems = [.. WatchItems.Select(x => x.Clone())]
        };
        return clone;
    }
}

