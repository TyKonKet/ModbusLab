namespace ModbusLab.Models;
public static class WatchStringFormats
{
    public const string AsciiTwoCharsPerRegister = "ASCII, 2 chars/register";
    public const string AsciiHighBytePerRegister = "ASCII, high byte/register";
    public const string AsciiLowBytePerRegister = "ASCII, low byte/register";
    public const string Utf8TwoBytesPerRegister = "UTF-8, 2 bytes/register";
    public const string Latin1TwoCharsPerRegister = "Latin-1, 2 chars/register";
    public const string Utf16OneCharPerRegister = "UTF-16, 1 char/register";

    public static readonly string[] Supported =
    [
        AsciiTwoCharsPerRegister,
        AsciiHighBytePerRegister,
        AsciiLowBytePerRegister,
        Utf8TwoBytesPerRegister,
        Latin1TwoCharsPerRegister,
        Utf16OneCharPerRegister
    ];

    public static string Normalize(string? value)
    {
        return Supported.FirstOrDefault(x => string.Equals(x, value, StringComparison.OrdinalIgnoreCase)) ?? AsciiTwoCharsPerRegister;
    }
}

