namespace ModbusLab.Models;

public sealed class ServerExportEnvelope
{
    public const string CurrentFormat = "ModbusLab.ServerExport";
    public const int CurrentVersion = 1;

    public string Format { get; set; } = CurrentFormat;
    public int Version { get; set; } = CurrentVersion;
    public DateTimeOffset ExportedAt { get; set; } = DateTimeOffset.UtcNow;
    public ServerProfile? Server { get; set; }
}
