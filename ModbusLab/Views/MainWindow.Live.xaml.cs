using ModbusLab.Runtime;
using ModbusLab.ViewModels;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace ModbusLab;

public partial class MainWindow
{
    private void RefreshLiveViews()
    {
        var freezeStats = IsLiveUpdateFrozen("Stats");
        var freezeClients = IsLiveUpdateFrozen("Clients");
        var freezeBlocks = IsLiveUpdateFrozen("Blocks");
        var freezeLogs = IsLiveUpdateFrozen("Log");
        var snapshot = _viewModel.RefreshLiveSnapshot(freezeStats, freezeClients, freezeBlocks, freezeLogs);
        var selectedLogKey = GetLogKey(LogGrid.SelectedItem as ModbusLogEntry);
        UpdateLiveFreezeButtons();

        if (snapshot.Runtime is not { } runtime || snapshot.Metrics is not { } metrics)
        {
            SelectedStatusDot.Fill = Brushes.Gray;
            StatusEndpointText.Text = "";
            StatusErrorText.Text = "";
            StatusErrorText.Visibility = Visibility.Collapsed;
            StatusErrorSeparator.Visibility = Visibility.Collapsed;
            StatusSavedText.Text = "";
            StatusSavedText.Visibility = Visibility.Collapsed;
            StatusSavedSeparator.Visibility = Visibility.Collapsed;
            return;
        }

        SettingsEditor.IsEnabled = !runtime.Server.IsRunning;
        SelectedStatusDot.Fill = runtime.Server.IsRunning ? Brushes.LimeGreen : Brushes.Gray;
        StatusEndpointText.Text = runtime.Profile.Endpoint;
        var statusError = !string.IsNullOrWhiteSpace(runtime.Server.LastError)
            ? runtime.Server.LastError
            : !string.IsNullOrWhiteSpace(_viewModel.LastSaveError)
                ? $"Save failed: {_viewModel.LastSaveError}"
                : null;
        if (!string.IsNullOrWhiteSpace(statusError))
        {
            StatusErrorText.Text = statusError;
            StatusErrorText.ToolTip = statusError;
            StatusErrorText.Visibility = Visibility.Visible;
            StatusErrorSeparator.Visibility = Visibility.Visible;
        }
        else
        {
            StatusErrorText.Text = "";
            StatusErrorText.ToolTip = null;
            StatusErrorText.Visibility = Visibility.Collapsed;
            StatusErrorSeparator.Visibility = Visibility.Collapsed;
        }

        if (_viewModel.LastSavedAt.HasValue && string.IsNullOrWhiteSpace(_viewModel.LastSaveError))
        {
            StatusSavedText.Text = $"saved {_viewModel.LastSavedAt.Value:HH:mm:ss}";
            StatusSavedText.Visibility = Visibility.Visible;
            StatusSavedSeparator.Visibility = Visibility.Visible;
        }
        else
        {
            StatusSavedText.Text = "";
            StatusSavedText.Visibility = Visibility.Collapsed;
            StatusSavedSeparator.Visibility = Visibility.Collapsed;
        }

        RequestsTile.Value = metrics.Requests.ToString("N0");
        RpsTile.Value = snapshot.Rps.ToString("N1");
        InRateTile.Value = $"{FormatBytes(snapshot.InRate)}/s";
        OutRateTile.Value = $"{FormatBytes(snapshot.OutRate)}/s";
        ActiveClientsTile.Value = metrics.ActiveClients.ToString(CultureInfo.InvariantCulture);
        ConnectionsTile.Value = metrics.TotalConnections.ToString("N0");
        ErrorsTile.Value = metrics.Errors.ToString("N0");
        ExceptionsTile.Value = metrics.Exceptions.ToString("N0");
        LastLatencyTile.Value = FormatLatency(metrics.LastLatencyMs);
        AvgLatencyTile.Value = FormatLatency(metrics.AverageLatencyMs);

        if (!freezeStats)
        {
            RefreshGridItemsSafely(FunctionGrid, snapshot.FunctionCounts);
            RefreshStatsFooter(metrics);
        }

        if (!freezeClients)
        {
            RefreshGridItemsSafely(ClientsGrid, snapshot.Clients);
            RefreshClientFooter();
        }

        if (!freezeBlocks)
        {
            RefreshGridItemsSafely(BlocksGrid, snapshot.Blocks);
            RefreshBlockFooter();
        }

        if (!freezeLogs)
        {
            RefreshGridItemsSafely(LogGrid, snapshot.Logs);
            if (selectedLogKey is not null)
            {
                LogGrid.SelectedItem = snapshot.Logs.FirstOrDefault(x => GetLogKey(x) == selectedLogKey);
            }
        }

        RefreshGridItemsSafely(SimulationGrid, snapshot.SimulationRules);
        RefreshSimulationFooter();
        RefreshGridItemsSafely(FaultGrid, snapshot.FaultRules);
        RefreshRulesFooter();
        RefreshGridItemsSafely(ReactionsGrid, runtime.Profile.WriteReactionRules);
        RefreshReactionFooter();
        if (!IsGridInEditTransaction(WatchGrid))
        {
            MainWindowViewModel.RefreshWatchValues(runtime);
        }

        RefreshGridItemsSafely(WatchGrid, runtime.Profile.WatchItems);
        RefreshMemoryIfVisible();
        RefreshSimulationStatus(runtime);
        RefreshDiagnostics(runtime, metrics, snapshot);

        if (AppRuntimeOptions.Current.SelectDemoRow)
        {
            SelectDemoRowForCurrentPage();
        }
    }

    private bool IsLiveUpdateFrozen(string pageKey)
    {
        return _frozenLivePages.Contains(pageKey);
    }

    private void ToggleLiveUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Wpf.Ui.Controls.Button { Tag: string pageKey })
        {
            return;
        }

        if (!_frozenLivePages.Remove(pageKey))
        {
            _frozenLivePages.Add(pageKey);
        }

        UpdateLiveFreezeButtons();
        if (!IsLiveUpdateFrozen(pageKey))
        {
            RefreshLiveViews();
        }
    }

    private void ClearLiveUpdateFreeze(string pageKey)
    {
        if (_frozenLivePages.Remove(pageKey))
        {
            UpdateLiveFreezeButtons();
        }
    }

    private void FreezeLiveUpdatesForPage(string pageKey)
    {
        if (pageKey is not ("Clients" or "Blocks" or "Log" or "Stats"))
        {
            return;
        }

        _frozenLivePages.Add(pageKey);
        UpdateLiveFreezeButtons();
    }

    private void ClearLiveUpdateFreezes()
    {
        if (_frozenLivePages.Count == 0)
        {
            return;
        }

        _frozenLivePages.Clear();
        UpdateLiveFreezeButtons();
    }

    private void UpdateLiveFreezeButtons()
    {
        UpdateLiveFreezeButton(ClientsFreezeButton, "Clients");
        UpdateLiveFreezeButton(BlocksFreezeButton, "Blocks");
        UpdateLiveFreezeButton(LogFreezeButton, "Log");
        UpdateLiveFreezeButton(StatsFreezeButton, "Stats");
    }

    private void UpdateLiveFreezeButton(Wpf.Ui.Controls.Button button, string pageKey)
    {
        var frozen = IsLiveUpdateFrozen(pageKey);
        button.Content = frozen ? "Resume live" : "Freeze updates";
        button.Icon = new Wpf.Ui.Controls.SymbolIcon
        {
            Symbol = frozen ? Wpf.Ui.Controls.SymbolRegular.Play20 : Wpf.Ui.Controls.SymbolRegular.Pause20
        };
        button.Appearance = frozen ? Wpf.Ui.Controls.ControlAppearance.Primary : Wpf.Ui.Controls.ControlAppearance.Secondary;
    }

    private static void RefreshGridItemsSafely(DataGrid grid, System.Collections.IEnumerable itemsSource)
    {
        if (IsGridInEditTransaction(grid))
        {
            return;
        }

        if (ReferenceEquals(grid.ItemsSource, itemsSource))
        {
            if (HasItemCountChanged(grid, itemsSource))
            {
                grid.Items.Refresh();
            }

            return;
        }

        grid.ItemsSource = itemsSource;
    }

    private static bool HasItemCountChanged(DataGrid grid, System.Collections.IEnumerable itemsSource)
    {
        var sourceCount = itemsSource switch
        {
            System.Collections.ICollection collection => collection.Count,
            _ => itemsSource.Cast<object>().Count()
        };

        return grid.Items.Count != sourceCount;
    }

    private static bool IsGridInEditTransaction(DataGrid grid)
    {
        if (grid.ItemsSource is null)
        {
            return false;
        }

        return CollectionViewSource.GetDefaultView(grid.ItemsSource) is IEditableCollectionView editable &&
               (editable.IsAddingNew || editable.IsEditingItem);
    }

    private static bool CommitGridEdit(DataGrid grid)
    {
        try
        {
            return grid.CommitEdit(DataGridEditingUnit.Cell, true) &&
                   grid.CommitEdit(DataGridEditingUnit.Row, true);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}



