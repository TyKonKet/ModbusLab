using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using UiMenuItem = Wpf.Ui.Controls.MenuItem;
using UiSymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace ModbusLab;

public partial class MainWindow
{
    private void ConfigureGridHeaderMenu(DataGrid grid)
    {
        grid.PreviewMouseRightButtonDown -= Grid_PreviewMouseRightButtonDown;
        grid.PreviewMouseRightButtonDown += Grid_PreviewMouseRightButtonDown;
        grid.PreviewMouseLeftButtonDown -= DataGrid_ClearSelectionOnEmptyLeftClick;
        grid.PreviewMouseLeftButtonDown += DataGrid_ClearSelectionOnEmptyLeftClick;
    }

    private void ConfigureGridKeyboardShortcuts(DataGrid grid)
    {
        grid.RemoveHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(Grid_PreviewKeyDown));
        grid.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(Grid_PreviewKeyDown), true);
    }

    private void DataGrid_ClearSelectionOnEmptyLeftClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not DataGrid grid || e.OriginalSource is not DependencyObject source)
        {
            return;
        }

        if (FindParent<DataGridRow>(source) is not null ||
            FindParent<DataGridColumnHeader>(source) is not null ||
            FindParent<ScrollBar>(source) is not null)
        {
            return;
        }

        grid.SelectedItems.Clear();
        grid.SelectedItem = null;
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not DataGrid grid)
        {
            return;
        }

        var header = FindParent<DataGridColumnHeader>(e.OriginalSource as DependencyObject);
        if (header?.Column is null)
        {
            return;
        }

        var menu = CreateGridHeaderMenu(grid, header.Column);
        header.ContextMenu = menu;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void OpenGridHeaderMenu(DataGrid grid)
    {
        var column = grid.Columns
            .Where(x => x.Visibility == Visibility.Visible)
            .OrderBy(x => x.DisplayIndex)
            .FirstOrDefault();
        if (column is null)
        {
            return;
        }

        var menu = CreateGridHeaderMenu(grid, column);
        menu.PlacementTarget = grid;
        menu.Placement = PlacementMode.Relative;
        menu.HorizontalOffset = 120;
        menu.VerticalOffset = 70;
        menu.StaysOpen = true;
        _automationContextMenu = menu;
        menu.IsOpen = false;
        menu.IsOpen = true;
        menu.Focus();
    }

    private ContextMenu CreateGridHeaderMenu(DataGrid grid, DataGridColumn column)
    {
        var menu = new ContextMenu
        {
            HasDropShadow = false
        };
        menu.Items.Add(new UiMenuItem
        {
            Header = "Auto-size this column",
            Icon = CreateMenuIcon(UiSymbolRegular.ArrowFit20),
            Command = new ModbusLab.ViewModels.RelayCommand(_ =>
            {
                column.Width = DataGridLength.Auto;
                column.MinWidth = Math.Max(column.MinWidth, GetComfortableColumnWidth(column));
                ApplyCompactAutoSizeOverrides(grid, column);
                SaveUiState();
            })
        });
        menu.Items.Add(new UiMenuItem
        {
            Header = "Fill remaining width",
            Icon = CreateMenuIcon(UiSymbolRegular.ArrowMaximize20),
            IsEnabled = column.Visibility != Visibility.Visible || column.Width.UnitType != DataGridLengthUnitType.Star,
            Command = new ModbusLab.ViewModels.RelayCommand(_ =>
            {
                column.Visibility = Visibility.Visible;
                column.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
                column.MinWidth = Math.Max(column.MinWidth, GetComfortableColumnWidth(column));
                SaveUiState();
            })
        });
        menu.Items.Add(new UiMenuItem
        {
            Header = "Restore this column width",
            Icon = CreateMenuIcon(UiSymbolRegular.ArrowReset20),
            IsEnabled = HasDefaultColumnLayout(grid, column),
            Command = new ModbusLab.ViewModels.RelayCommand(_ =>
            {
                ResetGridColumnWidth(grid, column);
                SaveUiState();
            })
        });
        menu.Items.Add(new Separator());
        menu.Items.Add(new UiMenuItem
        {
            Header = "Auto-size all columns",
            Icon = CreateMenuIcon(UiSymbolRegular.ArrowAutofitContent20),
            Command = new ModbusLab.ViewModels.RelayCommand(_ =>
            {
                foreach (var item in grid.Columns)
                {
                    item.MinWidth = Math.Max(item.MinWidth, GetComfortableColumnWidth(item));
                    item.Width = DataGridLength.Auto;
                }

                ApplyCompactAutoSizeOverrides(grid);
                SaveUiState();
            })
        });
        menu.Items.Add(new UiMenuItem
        {
            Header = "Restore this grid layout",
            Icon = CreateMenuIcon(UiSymbolRegular.ArrowReset20),
            IsEnabled = HasDefaultGridLayout(grid),
            Command = new ModbusLab.ViewModels.RelayCommand(_ =>
            {
                var gridKey = GetGridKey(grid);
                _viewModel.Project.UiState.GridColumnLayouts.Remove(gridKey);
                _viewModel.Project.UiState.GridColumnWidths.Remove(gridKey);
                _viewModel.Project.UiState.GridHiddenColumns.Remove(gridKey);
                _viewModel.Project.UiState.GridFrozenColumnCounts.Remove(gridKey);
                grid.FrozenColumnCount = 0;
                ResetGridColumnWidths(grid);
                ApplyGridColumnVisibility(grid);
                SaveUiState();
            })
        });
        menu.Items.Add(new Separator());
        menu.Items.Add(new UiMenuItem
        {
            Header = "Pin columns to here",
            Icon = CreateMenuIcon(UiSymbolRegular.Pin20),
            IsEnabled = grid.FrozenColumnCount != CountVisibleColumnsThrough(grid, column),
            Command = new ModbusLab.ViewModels.RelayCommand(_ =>
            {
                grid.FrozenColumnCount = CountVisibleColumnsThrough(grid, column);
                SaveUiState();
            })
        });
        menu.Items.Add(new UiMenuItem
        {
            Header = "Unpin columns",
            Icon = CreateMenuIcon(UiSymbolRegular.PinOff20),
            IsEnabled = grid.FrozenColumnCount > 0,
            Command = new ModbusLab.ViewModels.RelayCommand(_ =>
            {
                grid.FrozenColumnCount = 0;
                SaveUiState();
            })
        });
        menu.Items.Add(BuildColumnsMenu(grid));

        return menu;
    }

    private UiMenuItem BuildColumnsMenu(DataGrid grid)
    {
        var menu = new UiMenuItem
        {
            Header = "Show or hide columns",
            Icon = CreateMenuIcon(UiSymbolRegular.Eye20)
        };
        var hiddenColumns = GetUserHiddenColumns(grid);
        foreach (var column in grid.Columns.OrderBy(x => x.DisplayIndex))
        {
            var key = GetColumnKey(column);
            var available = IsColumnAvailable(grid, column);
            var item = new UiMenuItem
            {
                Header = FormatColumnHeader(key),
                IsCheckable = true,
                IsChecked = available && !hiddenColumns.Contains(key),
                IsEnabled = available && (column.Visibility != Visibility.Visible || CountVisibleUserColumns(grid) > 1),
                Command = new ModbusLab.ViewModels.RelayCommand(_ =>
                {
                    ToggleColumnVisibility(grid, column);
                    SaveUiState();
                })
            };
            menu.Items.Add(item);
        }

        return menu;
    }

    private void ToggleColumnVisibility(DataGrid grid, DataGridColumn column)
    {
        if (!IsColumnAvailable(grid, column))
        {
            return;
        }

        var gridKey = GetGridKey(grid);
        var hiddenColumns = GetUserHiddenColumns(grid);
        var key = GetColumnKey(column);
        if (!hiddenColumns.Add(key))
        {
            hiddenColumns.Remove(key);
            _viewModel.Project.UiState.GridHiddenColumns[gridKey] = [.. hiddenColumns];
            ApplyGridColumnVisibility(grid);
            return;
        }

        if (CountVisibleUserColumns(grid, hiddenColumns) == 0)
        {
            hiddenColumns.Remove(key);
            return;
        }

        _viewModel.Project.UiState.GridHiddenColumns[gridKey] = [.. hiddenColumns];
        ApplyGridColumnVisibility(grid);
        grid.FrozenColumnCount = Math.Min(grid.FrozenColumnCount, grid.Columns.Count(x => x.Visibility == Visibility.Visible));
    }

    private static T? FindParent<T>(DependencyObject? current)
        where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T target)
            {
                return target;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }
}

