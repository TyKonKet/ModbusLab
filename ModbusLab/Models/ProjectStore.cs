using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ModbusLab.Models;
public static class ProjectStore
{
    private const int MaxBackupCount = 30;
    private const int MinLogCapacity = 100;
    private const int MaxLogCapacity = 500;
    private static string? _configuredPath;

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static bool SuppressSave { get; set; }

    public static void ConfigurePath(string? path)
    {
        _configuredPath = string.IsNullOrWhiteSpace(path)
            ? null
            : Path.GetFullPath(path);
    }

    public static string DefaultPath
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModbusLab");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "ModbusLab.modbuslab.json");
        }
    }

    public static string CurrentPath => _configuredPath ?? DefaultPath;

    public static ProjectModel Load()
    {
        try
        {
            if (!File.Exists(CurrentPath))
            {
                var defaultModel = ProjectModel.CreateDefault();
                defaultModel.IsFirstRun = true;
                return defaultModel;
            }

            var json = File.ReadAllText(CurrentPath);
            var model = JsonSerializer.Deserialize<ProjectModel>(json, JsonOptions) ?? ProjectModel.CreateDefault();
            NormalizeProject(model);
            if (model.Servers.Count == 0)
            {
                model.Servers.Add(ServerProfile.CreateDefault("Server 1", "0.0.0.0", 502));
            }

            foreach (var server in model.Servers)
            {
                NormalizeServer(server);
                server.Memory.EnsureDefaultSizes();
                server.StartupSnapshot?.EnsureDefaultSizes();
                ApplyStartupMemoryPolicy(server);
            }

            return model;
        }
        catch
        {
            return ProjectModel.CreateDefault();
        }
    }

    public static void NormalizeProject(ProjectModel model)
    {
        model.SkippedUpdateVersion = string.IsNullOrWhiteSpace(model.SkippedUpdateVersion)
            ? null
            : model.SkippedUpdateVersion.Trim();
        model.Mcp ??= new McpSettings();
        model.Mcp.Port = Math.Clamp(model.Mcp.Port, 1024, 65535);
        if (string.IsNullOrWhiteSpace(model.Mcp.AccessToken))
        {
            model.Mcp.AccessToken = McpSettings.GenerateAccessToken();
        }
    }

    public static void NormalizeServer(ServerProfile server)
    {
        server.LogCapacity = Math.Clamp(server.LogCapacity, MinLogCapacity, MaxLogCapacity);
        server.SimulationRules ??= [];
        server.FaultRules ??= [];
        server.WriteReactionRules ??= [];
        server.WatchItems ??= [];
        server.Memory ??= MemoryImage.CreateDefault();
        server.Memory.EnsureDefaultSizes();
        server.StartupSnapshot?.EnsureDefaultSizes();
    }

    public static void Save(ProjectModel model, bool createBackup = true)
    {
        if (SuppressSave)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(CurrentPath)!);

        if (createBackup)
        {
            BackupExistingConfig();
        }
        else
        {
            PruneBackups();
        }

        var json = JsonSerializer.Serialize(model, JsonOptions);
        File.WriteAllText(CurrentPath, json);
    }

    private static void ApplyStartupMemoryPolicy(ServerProfile server)
    {
        switch (server.StartupMemoryMode)
        {
            case StartupMemoryMode.ClearOnStartup:
                server.Memory = MemoryImage.CreateDefault();
                break;
            case StartupMemoryMode.RestoreSnapshot when server.StartupSnapshot is not null:
                server.Memory = server.StartupSnapshot.Clone();
                break;
        }
    }

    private static void BackupExistingConfig()
    {
        try
        {
            if (!File.Exists(CurrentPath))
            {
                return;
            }

            var backupDir = Path.Combine(Path.GetDirectoryName(CurrentPath)!, "Backups");
            Directory.CreateDirectory(backupDir);
            var backupPath = Path.Combine(backupDir, $"ModbusLab.{DateTime.Now:yyyyMMdd.HHmmss}.modbuslab.json");
            File.Copy(CurrentPath, backupPath, overwrite: false);

            PruneBackups();
        }
        catch
        {
            // Backups are best-effort and must not prevent saving the active project.
        }
    }

    private static void PruneBackups()
    {
        try
        {
            var backupDir = Path.Combine(Path.GetDirectoryName(CurrentPath)!, "Backups");
            if (!Directory.Exists(backupDir))
            {
                return;
            }

            foreach (var file in Directory.GetFiles(backupDir, "*.modbuslab.json")
                         .Select(x => new FileInfo(x))
                         .OrderByDescending(x => x.CreationTimeUtc)
                         .Skip(MaxBackupCount))
            {
                file.Delete();
            }
        }
        catch
        {
            // Backup cleanup is best-effort.
        }
    }
}

