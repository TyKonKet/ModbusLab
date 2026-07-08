namespace ModbusLab.Models;
public enum MemoryArea
{
    Coils,
    DiscreteInputs,
    HoldingRegisters,
    InputRegisters
}

public enum ByteOrderMode
{
    BigEndian,
    LittleEndian
}

public enum WordOrderMode
{
    HighWordFirst,
    LowWordFirst
}

public enum ModbusWriteMode
{
    Normal,
    ReadOnlyException,
    IgnoreWrites,
    LogOnly
}

public enum SimulationMode
{
    Disabled,
    Counter,
    Sine,
    Random,
    Toggle,
    Constant,
    Ramp,
    SquareWave,
    Pulse,
    Sawtooth,
    Noise
}

public enum SimulationTargetKind
{
    Address,
    Watch
}

public enum WriteReactionAction
{
    WriteValue,
    ResetTrigger,
    ToggleBit,
    IncrementRegister
}

public enum WriteReactionMatchOperator
{
    Equals,
    NotEquals,
    GreaterThan,
    GreaterOrEqual,
    LessThan,
    LessOrEqual
}

public enum WriteReactionEndpointKind
{
    Address,
    Watch
}

public enum WriteReactionTriggerScope
{
    ClientWritesOnly,
    ClientAndLocalWrites,
    ClientAndLocalWritesWhenRunning
}

public enum StartupMemoryMode
{
    KeepLastState,
    ClearOnStartup,
    RestoreSnapshot
}

public enum AppThemeMode
{
    System,
    Light,
    Dark
}

