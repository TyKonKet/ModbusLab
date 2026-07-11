using System.Windows;
using System.Windows.Controls;
using ModbusLab.Models;
using ModbusLab.ViewModels;

namespace ModbusLab;

public partial class AppSettingsWindow
{
    private readonly AppSettingsViewModel _viewModel;
    private readonly Action _restoreGridLayouts;
    private readonly Action _restoreWindowLayout;

    public AppSettingsWindow(
        AppThemeMode themeMode,
        int addressBase,
        bool showClassicAddresses,
        bool useLastRecordValuesForNewRows,
        bool automaticallyCheckForUpdates,
        McpSettings mcpSettings,
        bool mcpRunning,
        string? mcpLastError,
        Action restoreGridLayouts,
        Action restoreWindowLayout)
    {
        _viewModel = new AppSettingsViewModel(
            themeMode,
            addressBase,
            showClassicAddresses,
            useLastRecordValuesForNewRows,
            automaticallyCheckForUpdates,
            mcpSettings,
            mcpRunning,
            mcpLastError);
        _restoreGridLayouts = restoreGridLayouts;
        _restoreWindowLayout = restoreWindowLayout;
        DataContext = _viewModel;
        InitializeComponent();
        McpTokenBox.Password = _viewModel.McpAccessToken;
    }

    public AppThemeMode SelectedThemeMode => _viewModel.ThemeMode;
    public int AddressBase => Math.Clamp((int)Math.Round(_viewModel.AddressBase ?? 0d, MidpointRounding.AwayFromZero), 0, 1_000_000);
    public bool ShowClassicAddresses => _viewModel.ShowClassicAddresses;
    public bool UseLastRecordValuesForNewRows => _viewModel.UseLastRecordValuesForNewRows;
    public bool AutomaticallyCheckForUpdates => _viewModel.AutomaticallyCheckForUpdates;
    public McpSettings McpSettings => _viewModel.ToMcpSettings();

    private void RestoreGridLayouts_Click(object sender, RoutedEventArgs e)
    {
        _restoreGridLayouts();
    }

    private void RestoreWindowLayout_Click(object sender, RoutedEventArgs e)
    {
        _restoreWindowLayout();
    }

    private void RegenerateMcpToken_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.RegenerateMcpToken();
        McpTokenBox.Password = _viewModel.McpAccessToken;
    }

    private void CopyMcpEndpoint_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(_viewModel.McpEndpoint);
    }

    private void CopyMcpToken_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(_viewModel.McpAccessToken);
    }

    private void McpTokenBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox passwordBox)
        {
            _viewModel.McpAccessToken = passwordBox.Password;
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
