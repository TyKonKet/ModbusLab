using ModbusLab.Models;
using ModbusLab.Services;
using ModbusLab.ViewModels;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ModbusLab;

public partial class MainWindow
{
    private void RefreshMemory_Click(object sender, RoutedEventArgs e) => RefreshMemoryGrid();

    private void MemoryToolbar_Changed(object sender, SelectionChangedEventArgs e) => RefreshMemoryGrid();

    private void MemoryRangeNumber_Changed(object sender, Wpf.Ui.Controls.NumberBoxValueChangedEventArgs e)
    {
        if (!_loadingUiState)
        {
            RefreshMemoryGrid();
        }
    }

    private void RefreshMemoryIfVisible()
    {
        if (MemoryPage.Visibility == Visibility.Visible && !_isMemoryEditing && !IsGridInEditTransaction(MemoryGrid))
        {
            RefreshMemoryGrid(preserveSelection: true);
        }
    }

    private void RefreshMemoryGrid(bool preserveSelection = false)
    {
        if (SelectedRuntime is not { } runtime || MemoryAreaCombo.SelectedItem is null)
        {
            return;
        }

        if (!Enum.TryParse<MemoryArea>(MemoryAreaCombo.SelectedItem.ToString(), out var area))
        {
            return;
        }

        var selectedOffsets = preserveSelection
            ? MemoryGrid.SelectedItems.OfType<MemoryRow>().Select(x => x.Offset).ToHashSet()
            : [];
        var start = ReadNumberBoxValueOrDefault(MemoryStartNumber, 0);
        var end = ReadNumberBoxValueOrDefault(MemoryEndNumber, start + 79);
        if (end < start)
        {
            end = start;
        }

        var count = Math.Clamp(end - start + 1, 1, 500);
        var selectionSurvivesRefresh = preserveSelection &&
                                       _viewModel.MemoryRows.Count == count &&
                                       _viewModel.MemoryRows.Select((row, index) => row.Area == area && row.Offset == start + index).All(x => x);
        _viewModel.RefreshMemory(area, start, count);
        UpdateMemoryValueColumnMode();
        if (selectedOffsets.Count > 0 && !selectionSurvivesRefresh)
        {
            MemoryGrid.SelectedItems.Clear();
            foreach (var row in _viewModel.MemoryRows.Where(x => x.Area == area && selectedOffsets.Contains(x.Offset)))
            {
                MemoryGrid.SelectedItems.Add(row);
            }
        }
    }

    private void UpdateMemoryValueColumnMode()
    {
        ApplyGridColumnVisibility(MemoryGrid);
    }

    private void MemoryGrid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit || SelectedRuntime is not { } runtime || e.Row.Item is not MemoryRow row)
        {
            return;
        }

        if (row.IsBitArea || e.EditingElement is not TextBox textBox)
        {
            return;
        }

        try
        {
            _viewModel.SetMemoryValue(row, textBox.Text);
            Dispatcher.BeginInvoke(new Action(() => RefreshMemoryGrid(preserveSelection: true)), DispatcherPriority.Background);
        }
        catch (Exception ex)
        {
            _ = ModernDialog.WarningAsync(this, "Invalid value", ex.Message);
            Dispatcher.BeginInvoke(new Action(() => RefreshMemoryGrid(preserveSelection: true)), DispatcherPriority.Background);
        }
        finally
        {
            Dispatcher.BeginInvoke(new Action(() => _isMemoryEditing = false), DispatcherPriority.Background);
        }
    }

    private void MemoryGrid_BeginningEdit(object? sender, DataGridBeginningEditEventArgs e)
    {
        _isMemoryEditing = true;
    }

    private void MemoryBitValue_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } || sender is not FrameworkElement { DataContext: MemoryRow row })
        {
            return;
        }

        try
        {
            _viewModel.SetMemoryValue(row, row.BitValue ? "1" : "0");
            Dispatcher.BeginInvoke(new Action(() => RefreshMemoryGrid(preserveSelection: true)), DispatcherPriority.Background);
        }
        catch (Exception ex)
        {
            _ = ModernDialog.WarningAsync(this, "Invalid value", ex.Message);
            Dispatcher.BeginInvoke(new Action(() => RefreshMemoryGrid(preserveSelection: true)), DispatcherPriority.Background);
        }
    }

    private void MemoryGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MemoryGrid.SelectedItem is not MemoryRow row)
        {
            ClearMemoryFooter();
            return;
        }

        MemoryFooterTitle.Text = $"{row.Area} offset {row.Offset}";
        MemoryFooterAddress.Text = $"Address {row.Address}";
        MemoryFooterClassic.Text = $"Classic {DisplayOrFallback(row.Classic)}";
        MemoryFooterClassicBadge.Visibility = _viewModel.Project.ShowClassicAddresses ? Visibility.Visible : Visibility.Collapsed;
        MemoryFooterAccess.Text = $"Last {row.Access.ToLowerInvariant()} {DisplayOrFallback(row.LastAccess)}";
        MemoryFooterValue.Text = row.Value;
        MemoryFooterHex.Text = row.Hex;
        MemoryFooterInt16.Text = row.Int16;
        MemoryBitsPanel.Visibility = row.IsBitArea ? Visibility.Collapsed : Visibility.Visible;
        if (row.IsBitArea)
        {
            MemoryBitsGrid.Children.Clear();
            MemoryBitsGrid.ColumnDefinitions.Clear();
            MemoryBitsGrid.RowDefinitions.Clear();
        }
        else
        {
            BuildMemoryBitButtons(row);
        }
    }

    private async void ClearMemory_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || MemoryAreaCombo.SelectedItem is null)
        {
            return;
        }

        var area = Enum.Parse<MemoryArea>(MemoryAreaCombo.SelectedItem.ToString()!);
        if (!await ModernDialog.ConfirmAsync(this, "Clear memory area", $"Clear all values in {area} for '{runtime.Profile.Name}'?", "Clear", "Cancel"))
        {
            return;
        }

        _viewModel.ClearMemory(area);
        RefreshMemoryGrid();
    }

    private void MemoryContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        ClearSelectedMemoryMenuItem.IsEnabled = MemoryGrid.SelectedItems.OfType<MemoryRow>().Any();
    }

    private void ClearSelectedMemory_Click(object sender, RoutedEventArgs e)
    {
        var rows = MemoryGrid.SelectedItems.OfType<MemoryRow>().ToList();
        if (rows.Count == 0)
        {
            return;
        }

        _viewModel.ClearMemoryRows(rows);
        RefreshMemoryGrid(preserveSelection: true);
    }

    private async void CaptureSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { })
        {
            return;
        }

        _viewModel.CaptureStartupSnapshot();
        StartupMemoryCombo.SelectedItem = StartupMemoryMode.RestoreSnapshot.ToString();
        await ModernDialog.InfoAsync(this, "Memory snapshot", "Memory snapshot captured for this instance.");
    }

    private void UpdateMemoryClassicColumnVisibility()
    {
        ApplyGridColumnVisibility(MemoryGrid);
    }

    private static bool TryParseMemoryValue(string value, out ushort result)
    {
        if (bool.TryParse(value, out var bit))
        {
            result = bit ? (ushort)1 : (ushort)0;
            return true;
        }

        return ushort.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
    }

    private void ClearMemoryFooter()
    {
        MemoryFooterTitle.Text = "No memory row selected";
        MemoryFooterAddress.Text = "Address -";
        MemoryFooterClassic.Text = "Classic -";
        MemoryFooterClassicBadge.Visibility = _viewModel.Project.ShowClassicAddresses ? Visibility.Visible : Visibility.Collapsed;
        MemoryFooterAccess.Text = "Last access -";
        MemoryFooterValue.Text = "-";
        MemoryFooterHex.Text = "-";
        MemoryFooterInt16.Text = "-";
        MemoryBitsPanel.Visibility = Visibility.Visible;
        MemoryBitsGrid.Children.Clear();
        MemoryBitsGrid.ColumnDefinitions.Clear();
        MemoryBitsGrid.RowDefinitions.Clear();
    }

    private void BuildMemoryBitButtons(MemoryRow row)
    {
        MemoryBitsGrid.Children.Clear();
        MemoryBitsGrid.ColumnDefinitions.Clear();
        MemoryBitsGrid.RowDefinitions.Clear();
        if (!TryParseMemoryValue(row.Value, out var value))
        {
            return;
        }

        for (var column = 0; column < 8; column++)
        {
            MemoryBitsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        }

        for (var rowIndex = 0; rowIndex < 2; rowIndex++)
        {
            MemoryBitsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
        }

        for (var bit = 15; bit >= 0; bit--)
        {
            var isSet = (value & (1 << bit)) != 0;
            var button = new System.Windows.Controls.Primitives.ToggleButton
            {
                Content = bit.ToString(CultureInfo.InvariantCulture),
                Tag = bit,
                IsChecked = isSet,
                MinWidth = 42,
                Height = 32,
                Margin = new Thickness(2),
                ToolTip = $"Bit {bit}"
            };
            var visualIndex = 15 - bit;
            Grid.SetRow(button, visualIndex / 8);
            Grid.SetColumn(button, visualIndex % 8);
            button.Click += MemoryBit_Click;
            MemoryBitsGrid.Children.Add(button);
        }
    }

    private void MemoryBit_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } || MemoryGrid.SelectedItem is not MemoryRow row || sender is not System.Windows.Controls.Primitives.ToggleButton button || button.Tag is not int bit)
        {
            return;
        }

        if (!TryParseMemoryValue(row.Value, out var value))
        {
            return;
        }

        var mask = (ushort)(1 << bit);
        value = button.IsChecked == true ? (ushort)(value | mask) : (ushort)(value & ~mask);
        _viewModel.SetMemoryValue(row, value.ToString(CultureInfo.InvariantCulture));
        RefreshMemoryGrid();
        MemoryGrid.SelectedItem = _viewModel.MemoryRows.FirstOrDefault(x => x.Area == row.Area && x.Offset == row.Offset);
    }
}


