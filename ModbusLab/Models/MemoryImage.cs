namespace ModbusLab.Models;
public sealed class MemoryImage
{
    public bool[] Coils { get; set; } = [];
    public bool[] DiscreteInputs { get; set; } = [];
    public ushort[] HoldingRegisters { get; set; } = [];
    public ushort[] InputRegisters { get; set; } = [];

    public static MemoryImage CreateDefault(int bits = 10_000, int registers = 10_000)
    {
        return new MemoryImage
        {
            Coils = new bool[bits],
            DiscreteInputs = new bool[bits],
            HoldingRegisters = new ushort[registers],
            InputRegisters = new ushort[registers]
        };
    }

    public void EnsureDefaultSizes()
    {
        Coils = EnsureSize(Coils, 10_000);
        DiscreteInputs = EnsureSize(DiscreteInputs, 10_000);
        HoldingRegisters = EnsureSize(HoldingRegisters, 10_000);
        InputRegisters = EnsureSize(InputRegisters, 10_000);
    }

    public MemoryImage Clone()
    {
        return new MemoryImage
        {
            Coils = [.. Coils],
            DiscreteInputs = [.. DiscreteInputs],
            HoldingRegisters = [.. HoldingRegisters],
            InputRegisters = [.. InputRegisters]
        };
    }

    private static T[] EnsureSize<T>(T[]? source, int size)
    {
        if (source is not null && source.Length >= size)
        {
            return source;
        }

        var resized = new T[size];
        if (source is { Length: > 0 })
        {
            Array.Copy(source, resized, source.Length);
        }

        return resized;
    }
}

