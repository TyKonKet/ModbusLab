using System.Windows;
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
        Action restoreGridLayouts,
        Action restoreWindowLayout)
    {
        _viewModel = new AppSettingsViewModel(themeMode, addressBase, showClassicAddresses, useLastRecordValuesForNewRows);
        _restoreGridLayouts = restoreGridLayouts;
        _restoreWindowLayout = restoreWindowLayout;
        DataContext = _viewModel;
        InitializeComponent();
    }

    public AppThemeMode SelectedThemeMode => _viewModel.ThemeMode;
    public int AddressBase => Math.Clamp((int)Math.Round(_viewModel.AddressBase ?? 0d, MidpointRounding.AwayFromZero), 0, 1_000_000);
    public bool ShowClassicAddresses => _viewModel.ShowClassicAddresses;
    public bool UseLastRecordValuesForNewRows => _viewModel.UseLastRecordValuesForNewRows;

    private void RestoreGridLayouts_Click(object sender, RoutedEventArgs e)
    {
        _restoreGridLayouts();
    }

    private void RestoreWindowLayout_Click(object sender, RoutedEventArgs e)
    {
        _restoreWindowLayout();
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
