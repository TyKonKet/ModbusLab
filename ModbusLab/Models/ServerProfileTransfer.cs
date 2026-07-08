using System.IO;
using System.Text.Json;

namespace ModbusLab.Models;

public static class ServerProfileTransfer
{
    public const string FileExtension = ".modbuslab-server.json";
    public const string FileFilter = "ModbusLab server (*.modbuslab-server.json)|*.modbuslab-server.json|JSON files (*.json)|*.json|All files (*.*)|*.*";

    public static void Export(ServerProfile server, string path)
    {
        var envelope = new ServerExportEnvelope
        {
            ExportedAt = DateTimeOffset.UtcNow,
            Server = server
        };

        var json = JsonSerializer.Serialize(envelope, ProjectStore.JsonOptions);
        File.WriteAllText(path, json);
    }

    public static ServerProfile Import(string path)
    {
        ServerExportEnvelope? envelope;
        try
        {
            var json = File.ReadAllText(path);
            envelope = JsonSerializer.Deserialize<ServerExportEnvelope>(json, ProjectStore.JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The selected file is not a valid ModbusLab server export.", ex);
        }

        if (envelope is null ||
            !string.Equals(envelope.Format, ServerExportEnvelope.CurrentFormat, StringComparison.Ordinal) ||
            envelope.Version != ServerExportEnvelope.CurrentVersion ||
            envelope.Server is null)
        {
            throw new InvalidDataException("The selected file is not a supported ModbusLab server export.");
        }

        ProjectStore.NormalizeServer(envelope.Server);
        return envelope.Server;
    }

    public static string BuildDefaultFileName(string serverName)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var safeName = new string((string.IsNullOrWhiteSpace(serverName) ? "Server" : serverName.Trim())
            .Select(c => invalid.Contains(c) ? '_' : c)
            .ToArray());

        safeName = string.Join(" ", safeName.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return $"{(string.IsNullOrWhiteSpace(safeName) ? "Server" : safeName)}{FileExtension}";
    }
}
