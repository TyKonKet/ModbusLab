using ModbusLab.Models;

namespace ModbusLab.ViewModels;

public sealed class AppSettingsViewModel(
    AppThemeMode themeMode,
    int addressBase,
    bool showClassicAddresses,
    bool useLastRecordValuesForNewRows,
    bool automaticallyCheckForUpdates,
    McpSettings mcpSettings,
    bool mcpRunning,
    string? mcpLastError) : ObservableObject
{
    private AppThemeMode _themeMode = themeMode;
    private double? _addressBase = addressBase;
    private bool _showClassicAddresses = showClassicAddresses;
    private bool _useLastRecordValuesForNewRows = useLastRecordValuesForNewRows;
    private bool _automaticallyCheckForUpdates = automaticallyCheckForUpdates;
    private bool _mcpEnabled = mcpSettings.Enabled;
    private double? _mcpPort = mcpSettings.Port;
    private string _mcpAccessToken = string.IsNullOrWhiteSpace(mcpSettings.AccessToken) ? McpSettings.GenerateAccessToken() : mcpSettings.AccessToken;
    private bool _mcpRequireToken = mcpSettings.RequireToken;
    private bool _mcpAllowMutations = mcpSettings.AllowMutations;

    public string[] ThemeModes { get; } = Enum.GetNames<AppThemeMode>();

    public string ThemeModeText
    {
        get => _themeMode.ToString();
        set
        {
            if (Enum.TryParse<AppThemeMode>(value, out var mode))
            {
                ThemeMode = mode;
            }
        }
    }

    public AppThemeMode ThemeMode
    {
        get => _themeMode;
        set => SetProperty(ref _themeMode, value);
    }

    public double? AddressBase
    {
        get => _addressBase;
        set => SetProperty(ref _addressBase, value);
    }

    public bool ShowClassicAddresses
    {
        get => _showClassicAddresses;
        set => SetProperty(ref _showClassicAddresses, value);
    }

    public bool UseLastRecordValuesForNewRows
    {
        get => _useLastRecordValuesForNewRows;
        set => SetProperty(ref _useLastRecordValuesForNewRows, value);
    }

    public bool AutomaticallyCheckForUpdates
    {
        get => _automaticallyCheckForUpdates;
        set => SetProperty(ref _automaticallyCheckForUpdates, value);
    }

    public bool McpEnabled
    {
        get => _mcpEnabled;
        set => SetProperty(ref _mcpEnabled, value);
    }

    public double? McpPort
    {
        get => _mcpPort;
        set
        {
            if (SetProperty(ref _mcpPort, value))
            {
                OnPropertyChanged(nameof(McpEndpoint));
            }
        }
    }

    public string McpAccessToken
    {
        get => _mcpAccessToken;
        set => SetProperty(ref _mcpAccessToken, value ?? "");
    }

    public bool McpRequireToken
    {
        get => _mcpRequireToken;
        set => SetProperty(ref _mcpRequireToken, value);
    }

    public bool McpAllowMutations
    {
        get => _mcpAllowMutations;
        set => SetProperty(ref _mcpAllowMutations, value);
    }

    public string McpEndpoint => $"http://127.0.0.1:{NormalizedMcpPort}/mcp";

    public string McpStatus => mcpRunning
        ? "Running"
        : string.IsNullOrWhiteSpace(mcpLastError) ? "Stopped" : $"Error: {mcpLastError}";

    public McpSettings ToMcpSettings()
    {
        return new McpSettings
        {
            Enabled = McpEnabled,
            Port = NormalizedMcpPort,
            AccessToken = string.IsNullOrWhiteSpace(McpAccessToken) ? McpSettings.GenerateAccessToken() : McpAccessToken,
            RequireToken = McpRequireToken,
            AllowMutations = McpAllowMutations
        };
    }

    public void RegenerateMcpToken()
    {
        McpAccessToken = McpSettings.GenerateAccessToken();
    }

    private int NormalizedMcpPort => Math.Clamp((int)Math.Round(McpPort ?? 8765d, MidpointRounding.AwayFromZero), 1024, 65535);
}
