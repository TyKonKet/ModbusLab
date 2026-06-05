using ModbusLab.Models;
using System.Globalization;

namespace ModbusLab;

internal sealed class AppRuntimeOptions
{
    public string? SettingsPath { get; init; }
    public AppThemeMode? ThemeOverride { get; init; }
    public string? SelectedTab { get; init; }
    public double? WindowWidth { get; init; }
    public double? WindowHeight { get; init; }
    public double? WindowLeft { get; init; }
    public double? WindowTop { get; init; }
    public bool Topmost { get; init; }
    public bool SkipRestoreRunning { get; init; }
    public bool StartSelectedServer { get; init; }
    public bool SelectDemoRow { get; init; }
    public string? AutomationSurface { get; init; }
    public bool IsAutomationRun { get; init; }

    public static AppRuntimeOptions Current { get; private set; } = new();

    public static void Initialize(string[] args)
    {
        Current = Parse(args);
    }

    public AppThemeMode ResolveTheme(AppThemeMode projectTheme) => ThemeOverride ?? projectTheme;

    private static AppRuntimeOptions Parse(string[] args)
    {
        var builder = new Builder();
        var automation = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--settings":
                    builder.SettingsPath = RequireValue(args, ref i, arg);
                    automation = true;
                    break;
                case "--theme":
                    builder.ThemeOverride = ParseTheme(RequireValue(args, ref i, arg));
                    automation = true;
                    break;
                case "--selected-tab":
                    builder.SelectedTab = RequireValue(args, ref i, arg);
                    automation = true;
                    break;
                case "--window-size":
                    ParseWindowSize(RequireValue(args, ref i, arg), builder);
                    automation = true;
                    break;
                case "--window-position":
                    ParseWindowPosition(RequireValue(args, ref i, arg), builder);
                    automation = true;
                    break;
                case "--topmost":
                    builder.Topmost = true;
                    automation = true;
                    break;
                case "--skip-restore-running":
                    builder.SkipRestoreRunning = true;
                    automation = true;
                    break;
                case "--start-selected-server":
                    builder.StartSelectedServer = true;
                    automation = true;
                    break;
                case "--select-demo-row":
                    builder.SelectDemoRow = true;
                    automation = true;
                    break;
                case "--automation-surface":
                    builder.AutomationSurface = ParseAutomationSurface(RequireValue(args, ref i, arg));
                    automation = true;
                    break;
            }
        }

        builder.IsAutomationRun = automation;
        return builder.Build();
    }

    private static string RequireValue(string[] args, ref int index, string optionName)
    {
        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"{optionName} requires a value.");
        }

        index++;
        return args[index];
    }

    private static AppThemeMode ParseTheme(string value) => value.ToLowerInvariant() switch
    {
        "light" => AppThemeMode.Light,
        "dark" => AppThemeMode.Dark,
        "system" => AppThemeMode.System,
        _ => throw new ArgumentException("--theme must be one of: light, dark, system.")
    };

    private static string ParseAutomationSurface(string value) => value.ToLowerInvariant() switch
    {
        "app-settings" => "app-settings",
        "record-editor" => "record-editor",
        "grid-context-menu" => "grid-context-menu",
        "grid-header-menu" => "grid-header-menu",
        "live-freeze" => "live-freeze",
        _ => throw new ArgumentException("--automation-surface must be one of: app-settings, record-editor, grid-context-menu, grid-header-menu, live-freeze.")
    };

    private static void ParseWindowSize(string value, Builder builder)
    {
        var parts = value.Split('x', 'X');
        if (parts.Length != 2 ||
            !TryParsePositiveDouble(parts[0], out var width) ||
            !TryParsePositiveDouble(parts[1], out var height))
        {
            throw new ArgumentException("--window-size must use the form <width>x<height>, for example 1440x900.");
        }

        builder.WindowWidth = width;
        builder.WindowHeight = height;
    }

    private static void ParseWindowPosition(string value, Builder builder)
    {
        var parts = value.Split(',');
        if (parts.Length != 2 ||
            !TryParseDouble(parts[0], out var left) ||
            !TryParseDouble(parts[1], out var top))
        {
            throw new ArgumentException("--window-position must use the form <x>,<y>, for example 120,80.");
        }

        builder.WindowLeft = left;
        builder.WindowTop = top;
    }

    private static bool TryParsePositiveDouble(string value, out double result) =>
        TryParseDouble(value, out result) && result > 0;

    private static bool TryParseDouble(string value, out double result) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result);

    private sealed class Builder
    {
        public string? SettingsPath { get; set; }
        public AppThemeMode? ThemeOverride { get; set; }
        public string? SelectedTab { get; set; }
        public double? WindowWidth { get; set; }
        public double? WindowHeight { get; set; }
        public double? WindowLeft { get; set; }
        public double? WindowTop { get; set; }
        public bool Topmost { get; set; }
        public bool SkipRestoreRunning { get; set; }
        public bool StartSelectedServer { get; set; }
        public bool SelectDemoRow { get; set; }
        public string? AutomationSurface { get; set; }
        public bool IsAutomationRun { get; set; }

        public AppRuntimeOptions Build() => new()
        {
            SettingsPath = SettingsPath,
            ThemeOverride = ThemeOverride,
            SelectedTab = SelectedTab,
            WindowWidth = WindowWidth,
            WindowHeight = WindowHeight,
            WindowLeft = WindowLeft,
            WindowTop = WindowTop,
            Topmost = Topmost,
            SkipRestoreRunning = SkipRestoreRunning,
            StartSelectedServer = StartSelectedServer,
            SelectDemoRow = SelectDemoRow,
            AutomationSurface = AutomationSurface,
            IsAutomationRun = IsAutomationRun
        };
    }
}
