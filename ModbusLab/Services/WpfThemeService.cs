using ModbusLab.Models;
using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace ModbusLab.Services;

internal static class WpfThemeService
{
    public static void Apply(AppThemeMode mode, Window? window = null)
    {
        if (window is { IsLoaded: true })
        {
            TryUnwatch(window);
        }

        var theme = mode switch
        {
            AppThemeMode.Dark => ApplicationTheme.Dark,
            AppThemeMode.Light => ApplicationTheme.Light,
            _ => ToApplicationTheme(ApplicationThemeManager.GetSystemTheme())
        };

        ApplicationThemeManager.Apply(theme, WindowBackdropType.Mica, updateAccent: true);
        ApplyAppBrushes(theme);
        if (Application.Current is not null)
        {
            foreach (Window openWindow in Application.Current.Windows)
            {
                if (openWindow.IsLoaded)
                {
                    ApplicationThemeManager.Apply(openWindow);
                }
            }
        }

        if (window is { IsLoaded: true })
        {
            ApplicationThemeManager.Apply(window);
        }

        if (mode == AppThemeMode.System && window is { IsLoaded: true })
        {
            SystemThemeWatcher.Watch(window, WindowBackdropType.Mica, updateAccents: true);
        }
    }

    public static void Unwatch(Window window)
    {
        if (window.IsLoaded)
        {
            TryUnwatch(window);
        }
    }

    private static void TryUnwatch(Window window)
    {
        try
        {
            SystemThemeWatcher.UnWatch(window);
        }
        catch (InvalidOperationException)
        {
            // WPF UI throws if the window is not loaded or has no hook yet.
        }
    }

    private static ApplicationTheme ToApplicationTheme(SystemTheme theme)
    {
        return theme switch
        {
            SystemTheme.Dark or SystemTheme.Glow or SystemTheme.CapturedMotion => ApplicationTheme.Dark,
            SystemTheme.HCBlack or SystemTheme.HC1 or SystemTheme.HC2 => ApplicationTheme.HighContrast,
            _ => ApplicationTheme.Light
        };
    }

    private static void ApplyAppBrushes(ApplicationTheme theme)
    {
        if (Application.Current is null)
        {
            return;
        }

        var dark = theme == ApplicationTheme.Dark;
        SetBrush("ModbusReadBrush", dark ? "#6CCB5F" : "#2E7D32");
        SetBrush("ModbusWriteBrush", dark ? "#FFB44D" : "#B26A00");
        SetBrush("ModbusReadCoilsBrush", dark ? "#70D86A" : "#2F8F46");
        SetBrush("ModbusReadDiscreteInputsBrush", dark ? "#58D0A7" : "#167C68");
        SetBrush("ModbusReadHoldingRegistersBrush", dark ? "#8FDD58" : "#4E8D21");
        SetBrush("ModbusReadInputRegistersBrush", dark ? "#53C7E0" : "#1C6F8C");
        SetBrush("ModbusWriteCoilsBrush", dark ? "#F5D35E" : "#9A7500");
        SetBrush("ModbusWriteHoldingRegistersBrush", dark ? "#FFAB4F" : "#B25A00");
        SetBrush("ModbusWriteMaskRegisterBrush", dark ? "#FF7A6C" : "#B8482D");
        SetBrush("ModbusUnknownFunctionBrush", dark ? "#9A9A9A" : "#737373");
        SetBrush("MemoryReadIndicatorBrush", dark ? "#6CCB5F" : "#2E7D32");
        SetBrush("MemoryWriteIndicatorBrush", dark ? "#FFB44D" : "#B26A00");
        SetBrush("ServerStartIconBrush", dark ? "#6CCB5F" : "#107C41");
        SetBrush("ServerStopIconBrush", dark ? "#FF8A7A" : "#C42B1C");
    }

    private static void SetBrush(string key, string color)
    {
        Application.Current.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }
}
