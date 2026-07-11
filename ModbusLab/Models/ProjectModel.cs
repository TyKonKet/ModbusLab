using System.Text.Json.Serialization;

namespace ModbusLab.Models;
public sealed class ProjectModel
{
    public int FormatVersion { get; set; } = ProjectStore.CurrentFormatVersion;
    public List<ServerProfile> Servers { get; set; } = [];
    public AppThemeMode? ThemeMode { get; set; }
    public int AddressBase { get; set; }
    public bool ShowClassicAddresses { get; set; }
    public bool UseLastRecordValuesForNewRows { get; set; } = true;
    public bool AutomaticallyCheckForUpdates { get; set; } = true;
    public string? SkippedUpdateVersion { get; set; }
    public McpSettings Mcp { get; set; } = new();
    public UiState UiState { get; set; } = new();

    [JsonIgnore]
    public AppThemeMode EffectiveThemeMode => ThemeMode ?? AppThemeMode.System;

    [JsonIgnore]
    public bool IsFirstRun { get; set; }

    public static ProjectModel CreateDefault()
    {
        var model = new ProjectModel
        {
            ThemeMode = AppThemeMode.System
        };
        model.Servers.Add(ServerProfile.CreateDefault("Server 1", "0.0.0.0", 502));
        return model;
    }
}

