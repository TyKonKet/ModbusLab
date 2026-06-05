using ModbusLab.Models;

namespace ModbusLab.ViewModels;

public sealed class AppSettingsViewModel(AppThemeMode themeMode, int addressBase, bool showClassicAddresses, bool useLastRecordValuesForNewRows) : ObservableObject
{
    private AppThemeMode _themeMode = themeMode;
    private double? _addressBase = addressBase;
    private bool _showClassicAddresses = showClassicAddresses;
    private bool _useLastRecordValuesForNewRows = useLastRecordValuesForNewRows;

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
}
