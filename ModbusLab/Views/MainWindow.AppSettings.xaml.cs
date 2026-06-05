using ModbusLab.Services;
using System.Windows;

namespace ModbusLab;

public partial class MainWindow
{
    private void AppSettings_Click(object sender, RoutedEventArgs e)
    {
        ShowAppSettingsDialog();
    }

    private void ShowAppSettingsDialog()
    {
        var project = _viewModel.Project;
        var dialog = new AppSettingsWindow(
            project.EffectiveThemeMode,
            project.AddressBase,
            project.ShowClassicAddresses,
            project.UseLastRecordValuesForNewRows,
            ResetAllGridLayouts,
            ResetWindowLayoutState)
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        project.ThemeMode = dialog.SelectedThemeMode;
        project.AddressBase = dialog.AddressBase;
        project.ShowClassicAddresses = dialog.ShowClassicAddresses;
        project.UseLastRecordValuesForNewRows = dialog.UseLastRecordValuesForNewRows;
        _viewModel.ApplyGlobalAddressDisplaySettings();
        WpfThemeService.Apply(dialog.SelectedThemeMode, this);
        UpdateMemoryClassicColumnVisibility();
        RefreshMemoryGrid();
        RefreshLiveViews();
        _viewModel.SaveNow();
    }
}


