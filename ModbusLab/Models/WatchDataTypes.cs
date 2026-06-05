namespace ModbusLab.Models;
public static class WatchDataTypes
{
    public const string Bool = "Bool";
    public const string Int16 = "Int16";
    public const string UInt16 = "UInt16";
    public const string Int32 = "Int32";
    public const string UInt32 = "UInt32";
    public const string Int64 = "Int64";
    public const string UInt64 = "UInt64";
    public const string Float32 = "Float32";
    public const string Double = "Double";
    public const string String = "String";

    public static readonly string[] Supported =
    [
        Bool,
        Int16,
        UInt16,
        Int32,
        UInt32,
        Int64,
        UInt64,
        Float32,
        Double,
        String
    ];

    public static readonly string[] RegisterSupported =
    [
        Bool,
        Int16,
        UInt16,
        Int32,
        UInt32,
        Int64,
        UInt64,
        Float32,
        Double,
        String
    ];

    public static readonly string[] BitSupported = [Bool];
    public static readonly MemoryArea[] Areas = Enum.GetValues<MemoryArea>();

    public static IReadOnlyList<string> ForArea(MemoryArea area)
    {
        return area is MemoryArea.Coils or MemoryArea.DiscreteInputs ? BitSupported : RegisterSupported;
    }

    public static string Normalize(string? dataType)
    {
        return Supported.FirstOrDefault(x => string.Equals(x, dataType, StringComparison.OrdinalIgnoreCase)) ?? UInt16;
    }

    public static string NormalizeForArea(MemoryArea area, string? dataType)
    {
        var normalized = Normalize(dataType);
        return ForArea(area).Contains(normalized) ? normalized : ForArea(area)[0];
    }

    public static bool IsVariableCount(string? dataType)
    {
        return string.Equals(Normalize(dataType), String, StringComparison.Ordinal);
    }

    public static int RegisterCount(string? dataType)
    {
        return Normalize(dataType) switch
        {
            Bool or Int16 or UInt16 => 1,
            Int32 or UInt32 or Float32 => 2,
            Int64 or UInt64 or Double => 4,
            _ => 1
        };
    }
}

