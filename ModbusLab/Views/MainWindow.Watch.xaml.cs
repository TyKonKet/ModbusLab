using ModbusLab.Models;
using ModbusLab.Runtime;
using ModbusLab.Services;
using ModbusLab.ViewModels;
using ModbusLab.Validation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ModbusLab;

public partial class MainWindow
{
    private void AddWatch_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || !CommitGridEdit(WatchGrid))
        {
            return;
        }

        var watch = CreateWatchItem(runtime);
        var validation = DomainValidator.ValidateWatch(watch, runtime.Profile.WatchItems);
        if (!validation.IsValid)
        {
            _ = ModernDialog.WarningAsync(this, "Invalid watch", validation.Issues[0].Message);
            return;
        }

        watch = validation.NormalizedValue;
        runtime.Profile.WatchItems.Add(watch);
        _viewModel.SaveNow();
        RefreshGridAfterCollectionMutation(WatchGrid);
        RefreshLiveViews();
    }

    private WatchItem CreateWatchItem(ServerRuntime runtime)
    {
        var item = _viewModel.Project.UseLastRecordValuesForNewRows && GetNewRecordTemplate<WatchItem>(WatchGrid, runtime.Profile.WatchItems) is { } source
            ? source.Clone()
            : new WatchItem();
        var usedNames = runtime.Profile.WatchItems.Select(watch => watch.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var index = runtime.Profile.WatchItems.Count + 1;
        while (usedNames.Contains($"Watch {index}"))
        {
            index++;
        }

        item.Name = $"Watch {index}";
        return item;
    }

    private void DeleteWatch_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || !CommitGridEdit(WatchGrid))
        {
            return;
        }

        var selected = WatchGrid.SelectedItems.OfType<WatchItem>().ToList();
        if (selected.Count == 0)
        {
            return;
        }

        foreach (var item in selected)
        {
            runtime.Profile.WatchItems.Remove(item);
        }

        _viewModel.SaveNow();
        RefreshGridAfterCollectionMutation(WatchGrid);
        RefreshLiveViews();
    }

    private void WatchContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        DeleteWatchMenuItem.IsEnabled = WatchGrid.SelectedItem is WatchItem;
    }

    private void WatchGrid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit)
        {
            return;
        }

        if (GetColumnKey(e.Column) == nameof(WatchItem.DisplayValue) &&
            e.Row.Item is WatchItem writeItem &&
            !writeItem.IsBoolType &&
            FindDescendant<TextBox>(e.EditingElement) is { } textBox)
        {
            QueueWatchValueWrite(writeItem, textBox.Text);
            return;
        }

        if (GetColumnKey(e.Column) == nameof(WatchItem.Name) &&
            e.Row.Item is WatchItem namedItem &&
            FindDescendant<TextBox>(e.EditingElement) is { } nameTextBox &&
            SelectedRuntime is { } namedRuntime)
        {
            var candidate = namedItem.Clone();
            candidate.Name = nameTextBox.Text;
            var validation = DomainValidator.ValidateWatch(candidate, namedRuntime.Profile.WatchItems, namedItem);
            if (!validation.IsValid)
            {
                e.Cancel = true;
                _ = ModernDialog.WarningAsync(this, "Invalid watch", validation.Issues[0].Message);
                return;
            }
        }

        if (GetColumnKey(e.Column) is nameof(WatchItem.Address) or nameof(WatchItem.Count) &&
            e.Row.Item is WatchItem numericItem &&
            FindDescendant<TextBox>(e.EditingElement) is { } numericTextBox &&
            SelectedRuntime is { } numericRuntime)
        {
            if (!int.TryParse(numericTextBox.Text, out var number))
            {
                e.Cancel = true;
                _ = ModernDialog.WarningAsync(this, "Invalid watch", "Enter a valid whole number.");
                return;
            }

            var candidate = numericItem.Clone();
            if (GetColumnKey(e.Column) == nameof(WatchItem.Address))
            {
                candidate.Address = number;
            }
            else
            {
                candidate.Count = number;
            }

            var validation = DomainValidator.ValidateWatch(candidate, numericRuntime.Profile.WatchItems, numericItem);
            if (!validation.IsValid)
            {
                e.Cancel = true;
                _ = ModernDialog.WarningAsync(this, "Invalid watch", validation.Issues[0].Message);
                return;
            }
        }

        QueueWatchValueRefresh(e.Row.Item as WatchItem);
    }

    private void WatchGrid_RowEditEnding(object? sender, DataGridRowEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit ||
            e.Row.Item is not WatchItem item ||
            SelectedRuntime is not { } runtime)
        {
            return;
        }

        var validation = DomainValidator.ValidateWatch(item, runtime.Profile.WatchItems, item);
        if (!validation.IsValid)
        {
            e.Cancel = true;
            item.CancelEdit();
            _ = ModernDialog.WarningAsync(this, "Invalid watch", validation.Issues[0].Message);
            return;
        }

        MainWindowViewModel.NormalizeWatchItem(item);
    }

    private void WatchCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 0 ||
            sender is not ComboBox { DataContext: WatchItem item } comboBox ||
            (!comboBox.IsKeyboardFocusWithin && !comboBox.IsDropDownOpen))
        {
            return;
        }

        MainWindowViewModel.NormalizeWatchItem(item);
        QueueWatchValueRefresh(item);
    }

    private void WatchBoolValue_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: WatchItem item } checkBox)
        {
            return;
        }

        QueueWatchValueWrite(item, checkBox.IsChecked == true ? "true" : "false");
    }

    private void QueueWatchValueRefresh(WatchItem? item)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (item is not null)
            {
                MainWindowViewModel.NormalizeWatchItem(item);
            }

            if (SelectedRuntime is { } runtime)
            {
                MainWindowViewModel.RefreshWatchValues(runtime);
            }

            _viewModel.SaveNow(createBackup: false);
        }), DispatcherPriority.Background);
    }

    private void QueueWatchValueWrite(WatchItem item, string value)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (SelectedRuntime is not { } runtime)
            {
                return;
            }

            try
            {
                _viewModel.WriteWatchValue(runtime, item, value);
                RefreshMemoryIfVisible();
            }
            catch (Exception ex) when (ex is ModbusException or InvalidOperationException or FormatException or OverflowException or ArgumentException)
            {
                MainWindowViewModel.RefreshWatchValues(runtime);
                _ = ModernDialog.WarningAsync(this, "Invalid watch value", ex.Message);
            }
        }), DispatcherPriority.Background);
    }

    private static T? FindDescendant<T>(DependencyObject? root)
        where T : DependencyObject
    {
        if (root is null)
        {
            return null;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                return match;
            }

            if (FindDescendant<T>(child) is { } descendant)
            {
                return descendant;
            }
        }

        return null;
    }
}



