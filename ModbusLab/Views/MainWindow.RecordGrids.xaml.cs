using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ModbusLab;

public partial class MainWindow
{
    private void Grid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }

        if (sender is not DataGrid grid || IsEditingInput(e.OriginalSource as DependencyObject))
        {
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        if ((modifiers & ModifierKeys.Control) == ModifierKeys.Control && key == Key.A)
        {
            grid.SelectAll();
            e.Handled = true;
            return;
        }

        if (!IsEditableRecordGrid(grid) || IsGridInEditTransaction(grid))
        {
            return;
        }

        if (key is Key.Delete)
        {
            DeleteRowsForGrid(grid);
            e.Handled = true;
            return;
        }

        if (key is Key.Enter or Key.Return)
        {
            AddRowForGrid(grid);
            e.Handled = true;
        }
    }

    private void WindowGridShortcut_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || e.OriginalSource is not DependencyObject source)
        {
            return;
        }

        var grid = FindParent<DataGrid>(source) ?? GetVisibleEditableGrid();
        if (grid is null)
        {
            return;
        }

        Grid_PreviewKeyDown(grid, e);
    }

    private bool IsEditableRecordGrid(DataGrid grid)
    {
        return ReferenceEquals(grid, SimulationGrid) ||
               ReferenceEquals(grid, FaultGrid) ||
               ReferenceEquals(grid, ReactionsGrid) ||
               ReferenceEquals(grid, WatchGrid);
    }

    private Wpf.Ui.Controls.DataGrid? GetVisibleEditableGrid()
    {
        if (WatchGrid.Visibility == Visibility.Visible)
        {
            return WatchGrid;
        }

        if (ReactionsPage.Visibility == Visibility.Visible)
        {
            return ReactionsGrid;
        }

        if (SimulationPage.Visibility == Visibility.Visible)
        {
            return SimulationGrid;
        }

        if (RulesPage.Visibility == Visibility.Visible)
        {
            return FaultGrid;
        }

        return null;
    }

    private static bool IsEditingInput(DependencyObject? source)
    {
        return FindParent<TextBox>(source) is not null ||
               FindParent<ComboBox>(source) is not null ||
               FindParent<CheckBox>(source) is not null;
    }

    private void AddRowForGrid(DataGrid grid)
    {
        if (ReferenceEquals(grid, SimulationGrid))
        {
            AddSimulationRule_Click(grid, new RoutedEventArgs());
        }
        else if (ReferenceEquals(grid, FaultGrid))
        {
            AddFaultRule_Click(grid, new RoutedEventArgs());
        }
        else if (ReferenceEquals(grid, ReactionsGrid))
        {
            AddReaction_Click(grid, new RoutedEventArgs());
        }
        else if (ReferenceEquals(grid, WatchGrid))
        {
            AddWatch_Click(grid, new RoutedEventArgs());
        }
    }

    private void DeleteRowsForGrid(DataGrid grid)
    {
        if (ReferenceEquals(grid, SimulationGrid))
        {
            DeleteSimulationRule_Click(grid, new RoutedEventArgs());
        }
        else if (ReferenceEquals(grid, FaultGrid))
        {
            DeleteFaultRule_Click(grid, new RoutedEventArgs());
        }
        else if (ReferenceEquals(grid, ReactionsGrid))
        {
            DeleteReaction_Click(grid, new RoutedEventArgs());
        }
        else if (ReferenceEquals(grid, WatchGrid))
        {
            DeleteWatch_Click(grid, new RoutedEventArgs());
        }
    }

    private static T? GetNewRecordTemplate<T>(DataGrid grid, IReadOnlyList<T> items)
        where T : class
    {
        return grid.SelectedItem as T ?? items.LastOrDefault();
    }

    private static void RefreshGridAfterCollectionMutation(DataGrid grid)
    {
        if (!IsGridInEditTransaction(grid))
        {
            grid.Items.Refresh();
        }
    }

    private void DataGrid_SelectRowOnRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid grid)
        {
            return;
        }

        var row = FindParent<DataGridRow>(e.OriginalSource as DependencyObject);
        if (row is null)
        {
            return;
        }

        if (grid.SelectedItems.Contains(row.Item))
        {
            row.Focus();
            e.Handled = true;
            return;
        }

        if (!row.IsSelected)
        {
            grid.SelectedItems.Clear();
            grid.SelectedItem = row.Item;
        }

        row.Focus();
        e.Handled = true;
    }
}


