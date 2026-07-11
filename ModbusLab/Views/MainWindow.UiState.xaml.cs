using ModbusLab.Services;
using System.Windows;

namespace ModbusLab;

public partial class MainWindow
{
    private void ApplyUiState()
    {
        _loadingUiState = true;
        try
        {
            ApplyWindowPlacement();

            if (_viewModel.Project.UiState.MainSplitterDistance > 0)
            {
                SidebarColumn.Width = new GridLength(Math.Clamp(_viewModel.Project.UiState.MainSplitterDistance, 292, 900));
            }

            MemoryStartNumber.Value = _viewModel.Project.UiState.MemoryStartAddress;
            MemoryEndNumber.Value = Math.Max(_viewModel.Project.UiState.MemoryEndAddress, _viewModel.Project.UiState.MemoryStartAddress);

            SelectPage(_viewModel.Project.UiState.SelectedTab, save: false);

            ApplyAllGridColumnState();
        }
        finally
        {
            _loadingUiState = false;
        }
    }

    private void SaveUiState(bool save = true)
    {
        if (_loadingUiState)
        {
            return;
        }

        _viewModel.Project.UiState.MainSplitterDistance = (int)Math.Round(Math.Max(292, SidebarColumn.ActualWidth > 0 ? SidebarColumn.ActualWidth : SidebarColumn.Width.Value));
        _viewModel.Project.UiState.SelectedTab = _selectedPageKey;
        SaveWindowPlacement();
        _viewModel.Project.UiState.MemoryStartAddress = ReadNumberBoxValueOrDefault(MemoryStartNumber, 0);
        _viewModel.Project.UiState.MemoryEndAddress = Math.Max(
            _viewModel.Project.UiState.MemoryStartAddress,
            ReadNumberBoxValueOrDefault(MemoryEndNumber, _viewModel.Project.UiState.MemoryStartAddress + 49));

        foreach (var grid in GetPersistedGrids())
        {
            var layouts = new Dictionary<string, string>();
            foreach (var column in grid.Columns)
            {
                var key = GetColumnKey(column);
                if (!string.IsNullOrWhiteSpace(key))
                {
                    layouts[key] = SerializeColumnWidth(column.Width);
                }
            }

            var gridKey = GetGridKey(grid);
            _viewModel.Project.UiState.GridColumnLayouts[gridKey] = layouts;
            _viewModel.Project.UiState.GridFrozenColumnCounts[gridKey] = grid.FrozenColumnCount;
            _viewModel.Project.UiState.GridColumnWidths.Remove(gridKey);
        }

        if (save)
        {
            _viewModel.SaveNow(createBackup: false);
        }
    }

    private void ApplyWindowPlacement()
    {
        if (_viewModel.Project.IsFirstRun)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Width = MinWidth;
            Height = MinHeight;
            return;
        }

        var state = _viewModel.Project.UiState;
        Width = Math.Clamp(WindowPlacementService.IsFinitePositive(state.WindowWidth) ? state.WindowWidth : MinWidth, MinWidth, SystemParameters.VirtualScreenWidth);
        Height = Math.Clamp(WindowPlacementService.IsFinitePositive(state.WindowHeight) ? state.WindowHeight : MinHeight, MinHeight, SystemParameters.VirtualScreenHeight);

        if (WindowPlacementService.IsFinite(state.WindowLeft) &&
            WindowPlacementService.IsFinite(state.WindowTop) &&
            WindowPlacementService.IsOnVirtualScreen(state.WindowLeft, state.WindowTop, Width, Height))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = state.WindowLeft;
            Top = state.WindowTop;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        if (state.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private void SaveWindowPlacement()
    {
        var state = _viewModel.Project.UiState;
        state.WindowMaximized = WindowState == WindowState.Maximized;

        if (WindowState == WindowState.Minimized)
        {
            return;
        }

        if (!WindowPlacementService.TryCapture(this, out var bounds))
        {
            return;
        }

        state.WindowLeft = bounds.Left;
        state.WindowTop = bounds.Top;
        state.WindowWidth = Math.Max(MinWidth, bounds.Width);
        state.WindowHeight = Math.Max(MinHeight, bounds.Height);
    }

    private void ResetWindowLayoutState()
    {
        var state = _viewModel.Project.UiState;
        state.MainSplitterDistance = 292;
        state.MemorySplitterDistance = 520;
        state.SelectedTab = "Memory";
        state.MemoryStartAddress = 0;
        state.MemoryEndAddress = 49;
        state.WindowLeft = Math.Max(SystemParameters.VirtualScreenLeft, (SystemParameters.VirtualScreenWidth - MinWidth) / 2);
        state.WindowTop = Math.Max(SystemParameters.VirtualScreenTop, (SystemParameters.VirtualScreenHeight - MinHeight) / 2);
        state.WindowWidth = MinWidth;
        state.WindowHeight = MinHeight;
        state.WindowMaximized = false;
        state.LogBytesWindowLeft = 0;
        state.LogBytesWindowTop = 0;
        state.LogBytesWindowWidth = 620;
        state.LogBytesWindowHeight = 520;
        state.LogBytesWindowPlacementSaved = false;
        state.ReactionEditorWindowLeft = 0;
        state.ReactionEditorWindowTop = 0;
        state.ReactionEditorWindowWidth = 760;
        state.ReactionEditorWindowHeight = 720;
        state.ReactionEditorWindowPlacementSaved = false;
        state.SimulationEditorWindowLeft = 0;
        state.SimulationEditorWindowTop = 0;
        state.SimulationEditorWindowWidth = 940;
        state.SimulationEditorWindowHeight = 700;
        state.SimulationEditorWindowPlacementSaved = false;
        state.FaultEditorWindowLeft = 0;
        state.FaultEditorWindowTop = 0;
        state.FaultEditorWindowWidth = 660;
        state.FaultEditorWindowHeight = 620;
        state.FaultEditorWindowPlacementSaved = false;

        WindowState = WindowState.Normal;
        Width = MinWidth;
        Height = MinHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SidebarColumn.Width = new GridLength(292);
        MemoryStartNumber.Value = 0;
        MemoryEndNumber.Value = 49;
        SelectPage("Memory", save: false);
        SaveUiState();
    }
}

