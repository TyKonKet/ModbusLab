using ModbusLab.Models;
using System.Globalization;

namespace ModbusLab;

public partial class MainWindow
{
    private static int ParseInt(string value, int min, int max, string name)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
        {
            throw new InvalidOperationException($"{name} must be a valid integer.");
        }

        return Math.Clamp(result, min, max);
    }

    private static int ReadNumberBoxValue(Wpf.Ui.Controls.NumberBox numberBox, int min, int max, string name)
    {
        var value = numberBox.Value;
        if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
        {
            throw new InvalidOperationException($"{name} must be a valid integer.");
        }

        return Math.Clamp((int)Math.Round(value.Value, MidpointRounding.AwayFromZero), min, max);
    }

    private static int ReadNumberBoxValueOrDefault(Wpf.Ui.Controls.NumberBox numberBox, int fallback)
    {
        var value = numberBox.Value;
        return value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value)
            ? (int)Math.Round(value.Value, MidpointRounding.AwayFromZero)
            : fallback;
    }

    private static string NormalizeRequiredText(string value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }

    private static int? ParseNullableIntOrDefault(string value, int? fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result)
            ? result
            : fallback;
    }

    private static T ParseEnumOrDefault<T>(object? value, T fallback)
        where T : struct, Enum
    {
        return Enum.TryParse<T>(value?.ToString(), out var result) ? result : fallback;
    }

    private static int ParseIntOrDefault(string value, int fallback)
    {
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : fallback;
    }

    private static string ShortMemoryArea(MemoryArea area)
    {
        return area switch
        {
            MemoryArea.HoldingRegisters => "Holding regs",
            MemoryArea.InputRegisters => "Input regs",
            MemoryArea.DiscreteInputs => "Discrete inputs",
            _ => area.ToString()
        };
    }

    private static string FormatClientTimestamp(DateTimeOffset value)
    {
        return value.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);
    }

    private static string FormatLatency(double value)
    {
        return value <= 0 ? "n/a" : $"{value:N2} ms";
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
}


