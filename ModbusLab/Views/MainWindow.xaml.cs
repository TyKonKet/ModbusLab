using ModbusLab.Models;
using ModbusLab.Mcp;
using ModbusLab.Runtime;
using ModbusLab.Services;
using ModbusLab.ViewModels;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace ModbusLab;

public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly MainWindowViewModel _viewModel;
    private readonly ProjectLoadResult _projectLoadResult;
    private readonly ModbusLabMcpFacade _mcpFacade;
    private readonly McpHostService _mcpHost;
    private readonly DispatcherTimer _uiTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private static readonly string[] ReactionTriggerScopeLabels =
    [
        "Client writes only",
        "Client and local writes",
        "Client and local writes while running"
    ];
    private bool _loadingSettings;
    private bool _loadingUiState;
    private bool _isMemoryEditing;
    private string _selectedPageKey = "Memory";
    private readonly HashSet<string> _frozenLivePages = [];
    private ContextMenu? _automationContextMenu;
    private Window? _automationMenuPreviewWindow;
    private readonly Dictionary<DataGrid, Dictionary<string, GridColumnLayout>> _defaultGridColumnLayouts = [];
    private bool _allowProjectSaveOnClose;
    private bool _runtimeServicesStarted;

    public MainWindow(ProjectLoadResult projectLoadResult)
    {
        _projectLoadResult = projectLoadResult;
        _allowProjectSaveOnClose = projectLoadResult.RecoveryState == ProjectRecoveryState.None;
        _viewModel = new MainWindowViewModel(projectLoadResult.Project, projectLoadResult.Warnings);
        _mcpFacade = new ModbusLabMcpFacade(_viewModel, Dispatcher);
        _mcpHost = new McpHostService(_mcpFacade);
        _mcpFacade.ConfigureMcpHost(
            () => new { _mcpHost.IsRunning, _mcpHost.Endpoint, _mcpHost.LastError },
            RestartMcpHostAsync);
        InitializeComponent();
        WpfThemeService.Apply(AppRuntimeOptions.Current.ResolveTheme(_viewModel.Project.EffectiveThemeMode));
        InitializeUi();
        _viewModel.NormalizeGlobalAddressDisplaySettings();
        _viewModel.InitializeRuntimes();
        _viewModel.ApplyGlobalAddressDisplaySettings();
        CaptureDefaultGridColumnLayouts();
        ApplyUiState();
        ApplyRuntimeOptions();
        RefreshInstanceList();
        InstancesList.SelectedIndex = InstancesList.Items.Count > 0 ? 0 : -1;

        _uiTimer.Tick += (_, _) => RefreshLiveViews();
        _saveTimer.Tick += (_, _) =>
        {
            SaveUiState();
        };
        _uiTimer.Start();
    }

    private ServerRuntime? SelectedRuntime => _viewModel.SelectedRuntime;

    private Task RestartMcpHostAsync()
    {
        ProjectStore.NormalizeProject(_viewModel.Project);
        return _mcpHost.RestartAsync(_viewModel.Project.Mcp);
    }

    private void InitializeUi()
    {
        ByteOrderCombo.ItemsSource = Enum.GetNames<ByteOrderMode>();
        WordOrderCombo.ItemsSource = Enum.GetNames<WordOrderMode>();
        WriteModeCombo.ItemsSource = Enum.GetNames<ModbusWriteMode>();
        StartupMemoryCombo.ItemsSource = Enum.GetNames<StartupMemoryMode>();
        ReactionTriggerScopeCombo.ItemsSource = ReactionTriggerScopeLabels;
        MemoryAreaCombo.ItemsSource = Enum.GetNames<MemoryArea>();
        MemoryAreaCombo.SelectedItem = MemoryArea.HoldingRegisters.ToString();
        DataObject.AddPastingHandler(UnitIdText, NumericTextBox_OnPaste);
        DataContext = _viewModel;
        InstancesList.ItemsSource = _viewModel.Instances;
        MemoryGrid.ItemsSource = _viewModel.MemoryRows;
        RemoveHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(WindowGridShortcut_PreviewKeyDown));
        AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(WindowGridShortcut_PreviewKeyDown), true);
        UpdateMemoryClassicColumnVisibility();
        RegisterSettingsChangeTracking();
        foreach (var grid in GetPersistedGrids())
        {
            ConfigureGridHeaderMenu(grid);
            ConfigureGridKeyboardShortcuts(grid);
        }
    }

    private void ApplyRuntimeOptions()
    {
        var options = AppRuntimeOptions.Current;
        if (!options.IsAutomationRun)
        {
            return;
        }

        Topmost = options.Topmost;

        if (options.WindowWidth.HasValue)
        {
            Width = Math.Clamp(options.WindowWidth.Value, MinWidth, SystemParameters.VirtualScreenWidth);
        }

        if (options.WindowHeight.HasValue)
        {
            Height = Math.Clamp(options.WindowHeight.Value, MinHeight, SystemParameters.VirtualScreenHeight);
        }

        if (options.WindowLeft.HasValue && options.WindowTop.HasValue)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = options.WindowLeft.Value;
            Top = options.WindowTop.Value;
        }

        if (!string.IsNullOrWhiteSpace(options.SelectedTab))
        {
            SelectPage(options.SelectedTab, save: false);
        }

        if (options.SelectDemoRow)
        {
            Dispatcher.BeginInvoke(SelectDemoRowForCurrentPage, DispatcherPriority.ContextIdle);
        }

        if (!string.IsNullOrWhiteSpace(options.AutomationSurface))
        {
            var timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(options.AutomationSurface == "live-freeze" ? 3600 : 1200)
            };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                OpenAutomationSurface(options.AutomationSurface);
            };
            timer.Start();
        }
    }

    private void OpenAutomationSurface(string? surface)
    {
        if (string.IsNullOrWhiteSpace(surface))
        {
            return;
        }

        Activate();
        Focus();
        SelectDemoRowForCurrentPage();

        switch (surface)
        {
            case "app-settings":
                ShowAppSettingsDialog();
                break;
            case "record-editor":
                OpenSelectedRecordEditor();
                break;
            case "grid-context-menu":
                OpenSelectedGridContextMenu();
                break;
            case "grid-header-menu":
                OpenSelectedGridHeaderMenu();
                break;
            case "live-freeze":
                FreezeLiveUpdatesForPage(_selectedPageKey);
                SelectDemoRowForCurrentPage();
                break;
        }
    }

    private void OpenSelectedRecordEditor()
    {
        switch (_selectedPageKey)
        {
            case "Simulation":
                EditSimulationRule_Click(this, new RoutedEventArgs());
                break;
            case "Rules":
                EditFaultRule_Click(this, new RoutedEventArgs());
                break;
            case "Reactions":
                EditReaction_Click(this, new RoutedEventArgs());
                break;
        }
    }

    private void OpenSelectedGridContextMenu()
    {
        if (GetGridForPage(_selectedPageKey) is not { } grid)
        {
            return;
        }

        grid.Focus();
        grid.UpdateLayout();
        OpenAutomationMenuPreview(GetRowContextMenuLabels(_selectedPageKey), 520, 210);
    }

    private void OpenSelectedGridHeaderMenu()
    {
        if (GetGridForPage(_selectedPageKey) is not { } grid)
        {
            return;
        }

        grid.Focus();
        grid.UpdateLayout();
        OpenAutomationMenuPreview(GetHeaderContextMenuLabels(), 580, 220);
    }

    private DataGrid? GetGridForPage(string pageKey) => pageKey switch
    {
        "Memory" => MemoryGrid,
        "Watch" => WatchGrid,
        "Simulation" => SimulationGrid,
        "Rules" => FaultGrid,
        "Reactions" => ReactionsGrid,
        "Clients" => ClientsGrid,
        "Blocks" => BlocksGrid,
        "Log" => LogGrid,
        "Stats" => FunctionGrid,
        _ => null
    };

    private static string[] GetHeaderContextMenuLabels() =>
    [
        "Auto-size this column",
        "Fill remaining width",
        "Restore this column width",
        "-",
        "Auto-size all columns",
        "Restore this grid layout",
        "-",
        "Pin columns to here",
        "Unpin columns",
        "Show or hide columns"
    ];

    private static string[] GetRowContextMenuLabels(string pageKey) => pageKey switch
    {
        "Memory" => ["Clear selected memory"],
        "Watch" => ["Add watch", "Delete selected watch"],
        "Simulation" => ["Add simulation rule", "Edit simulation rule", "-", "Reset selected hit counters", "Reset all hit counters", "-", "Delete selected rules"],
        "Rules" => ["Add rule", "Edit rule", "-", "Reset selected hit counters", "Reset all hit counters", "-", "Delete selected rules"],
        "Reactions" => ["Add reaction", "Edit reaction", "-", "Reset selected hit counters", "Reset all hit counters", "-", "Delete selected reactions"],
        "Clients" => ["Disconnect selected", "-", "Clear inactive", "Clear all inactive"],
        "Blocks" => ["Clear selected blocks", "Clear all blocks"],
        "Log" => ["Clear selected entries", "Clear all log entries"],
        "Stats" => ["Reset stats"],
        _ => []
    };

    private void OpenAutomationMenuPreview(IEnumerable<string> labels, double offsetX, double offsetY)
    {
        var panel = new StackPanel();

        foreach (var label in labels)
        {
            if (label == "-")
            {
                panel.Children.Add(new Separator { Margin = new Thickness(4, 4, 4, 4) });
                continue;
            }

            var item = new TextBlock
            {
                Text = label,
                FontSize = 14,
                Padding = new Thickness(14, 7, 18, 7),
                VerticalAlignment = VerticalAlignment.Center
            };
            item.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            panel.Children.Add(item);
        }

        var border = new Border
        {
            Padding = new Thickness(4),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Child = panel
        };
        border.SetResourceReference(Border.BackgroundProperty, "ApplicationBackgroundBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "ControlStrokeColorDefaultBrush");
        var menuSize = MeasureAutomationMenu(labels);
        border.Width = menuSize.Width;
        border.Height = menuSize.Height;

        _automationMenuPreviewWindow = new Window
        {
            Owner = this,
            Title = "ModbusLab automation menu",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            SizeToContent = SizeToContent.Manual,
            MinWidth = 0,
            MinHeight = 0,
            MaxWidth = menuSize.Width,
            MaxHeight = menuSize.Height,
            Width = menuSize.Width,
            Height = menuSize.Height,
            WindowStartupLocation = WindowStartupLocation.Manual,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Topmost = true,
            Left = Left + offsetX,
            Top = Top + offsetY,
            Content = border
        };

        _automationMenuPreviewWindow.Show();
        _automationMenuPreviewWindow.Activate();
    }

    private Size MeasureAutomationMenu(IEnumerable<string> labels)
    {
        var labelList = labels.ToList();
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var textWidth = labelList
            .Where(x => x != "-")
            .Select(x => new FormattedText(
                x,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface("Segoe UI"),
                14,
                Brushes.Black,
                dpi).Width)
            .DefaultIfEmpty(120)
            .Max();

        var width = Math.Ceiling(Math.Min(320d, Math.Max(170d, textWidth + 42d)));
        var height = Math.Ceiling((double)labelList.Sum(x => x == "-" ? 14 : 36) + 8d);
        return new Size(width, height);
    }

    private void SelectDemoRowForCurrentPage()
    {
        var pageKey = _selectedPageKey;
        switch (pageKey)
        {
            case "Memory":
                SelectGridItem(MemoryGrid, _viewModel.MemoryRows.Skip(6).FirstOrDefault() ?? _viewModel.MemoryRows.FirstOrDefault());
                break;
            case "Watch":
                SelectGridItem(WatchGrid, WatchGrid.Items.OfType<object>().FirstOrDefault());
                break;
            case "Simulation":
                SelectGridItem(SimulationGrid, SimulationGrid.Items.OfType<object>().FirstOrDefault());
                break;
            case "Rules":
                SelectGridItem(FaultGrid, FaultGrid.Items.OfType<object>().FirstOrDefault());
                break;
            case "Reactions":
                SelectGridItem(ReactionsGrid, ReactionsGrid.Items.OfType<object>().FirstOrDefault());
                break;
            case "Clients":
                SelectGridItem(ClientsGrid, ClientsGrid.Items.OfType<object>().FirstOrDefault());
                break;
            case "Blocks":
                SelectGridItem(BlocksGrid, BlocksGrid.Items.OfType<object>().FirstOrDefault());
                break;
            case "Log":
                SelectGridItem(LogGrid, LogGrid.Items.OfType<object>().FirstOrDefault());
                break;
            case "Stats":
                SelectGridItem(FunctionGrid, FunctionGrid.Items.OfType<object>().FirstOrDefault());
                break;
        }
    }

    private static void SelectGridItem(System.Windows.Controls.DataGrid grid, object? item)
    {
        if (item is null)
        {
            return;
        }

        grid.SelectedItems.Clear();
        grid.SelectedItem = item;
        grid.ScrollIntoView(item);
        grid.Focus();
    }

}
