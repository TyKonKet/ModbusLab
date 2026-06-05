using ModbusLab.Models;
using ModbusLab.Services;
using System.Threading;
using System.Windows;

namespace ModbusLab;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        AppRuntimeOptions.Initialize(e.Args);
        if (!AcquireSingleInstanceMutex())
        {
            MessageBox.Show(
                "ModbusLab is already running.",
                "ModbusLab",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        ProjectStore.ConfigurePath(AppRuntimeOptions.Current.SettingsPath);
        ProjectStore.SuppressSave = AppRuntimeOptions.Current.IsAutomationRun;

        var project = ProjectStore.Load();
        WpfThemeService.Apply(AppRuntimeOptions.Current.ResolveTheme(project.EffectiveThemeMode));

        base.OnStartup(e);

        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;
        base.OnExit(e);
    }

    private bool AcquireSingleInstanceMutex()
    {
        _singleInstanceMutex = new Mutex(initiallyOwned: true, "Local\\TyKonLab.ModbusLab", out var createdNew);
        if (createdNew)
        {
            return true;
        }

        _singleInstanceMutex.Dispose();
        _singleInstanceMutex = null;
        return false;
    }
}
