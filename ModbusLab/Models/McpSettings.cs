using System.Security.Cryptography;

namespace ModbusLab.Models;

public sealed class McpSettings
{
    public bool Enabled { get; set; }
    public int Port { get; set; } = 8765;
    public string AccessToken { get; set; } = GenerateAccessToken();
    public bool RequireToken { get; set; } = true;
    public bool AllowMutations { get; set; } = true;

    public static string GenerateAccessToken()
    {
        Span<byte> bytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
