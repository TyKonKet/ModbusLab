using ModbusLab.Runtime;
using ModbusLab.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ModbusLab;

public partial class MainWindow
{
    private void StatsContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        ClearStatsMenuItem.IsEnabled = SelectedRuntime?.Server.GetMetricsSnapshot() is { } metrics &&
                                       (metrics.Requests > 0 ||
                                        metrics.Errors > 0 ||
                                        metrics.Exceptions > 0 ||
                                        metrics.BytesIn > 0 ||
                                        metrics.BytesOut > 0 ||
                                        metrics.FunctionCounts.Count > 0);
    }

    private void FunctionGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshStatsFooter(SelectedRuntime?.Server.GetMetricsSnapshot());
    }

    private void RefreshStatsFooter(ServerMetricsSnapshot? metrics)
    {
        var selected = FunctionGrid.SelectedItems.OfType<FunctionCountRow>().ToList();
        if (metrics is null)
        {
            ClearStatsFooter();
            return;
        }

        StatsFooterErrors.Text = metrics.Errors.ToString("N0");
        StatsFooterExceptions.Text = metrics.Exceptions.ToString("N0");
        StatsFooterLastLatency.Text = FormatLatency(metrics.LastLatencyMs);
        StatsFooterAvgLatency.Text = FormatLatency(metrics.AverageLatencyMs);

        if (selected.Count == 0)
        {
            StatsFooterOperationDot.ClearValue(Shape.FillProperty);
            StatsFooterOperationDot.Fill = Brushes.Gray;
            StatsFooterTitle.Text = "No function selected";
            StatsFooterOperationBadge.Text = "All functions";
            StatsFooterFunctionBadge.Text = $"{FunctionGrid.Items.OfType<FunctionCountRow>().Count()} functions";
            StatsFooterRequests.Text = metrics.Requests.ToString("N0");
            StatsFooterShare.Text = metrics.Requests > 0 ? "-" : "n/a";
            return;
        }

        if (selected.Count > 1)
        {
            var operations = selected.Select(x => x.Operation).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var functions = selected.Select(x => x.FunctionCode).Distinct().ToList();
            var requests = selected.Sum(x => x.Requests);
            StatsFooterTitle.Text = $"{selected.Count} functions selected";
            StatsFooterOperationDot.SetResourceReference(
                Shape.FillProperty,
                operations.Count == 1 ? GetModbusOperationBrushKey(operations[0], functions.Count == 1 ? functions[0] : null, null) : "ModbusUnknownFunctionBrush");
            StatsFooterOperationBadge.Text = $"{selected.Count(x => x.Operation == "Read")} read / {selected.Count(x => x.Operation == "Write")} write";
            StatsFooterFunctionBadge.Text = $"{functions.Count} codes";
            StatsFooterRequests.Text = requests.ToString("N0");
            StatsFooterShare.Text = metrics.Requests > 0 ? $"{requests / (double)metrics.Requests:P1}" : "n/a";
            return;
        }

        var row = selected[0];
        StatsFooterTitle.Text = row.Function;
        StatsFooterOperationDot.SetResourceReference(Shape.FillProperty, GetModbusOperationBrushKey(row.Operation, row.FunctionCode, null));
        StatsFooterOperationBadge.Text = row.Operation;
        StatsFooterFunctionBadge.Text = $"Function {row.FunctionCode}";
        StatsFooterRequests.Text = row.Requests.ToString("N0");
        StatsFooterShare.Text = row.Share;
    }

    private void ClearStatsFooter()
    {
        StatsFooterOperationDot.ClearValue(Shape.FillProperty);
        StatsFooterOperationDot.Fill = Brushes.Gray;
        StatsFooterTitle.Text = "No function selected";
        StatsFooterOperationBadge.Text = "No selection";
        StatsFooterFunctionBadge.Text = "-";
        StatsFooterRequests.Text = "-";
        StatsFooterShare.Text = "-";
        StatsFooterErrors.Text = "-";
        StatsFooterExceptions.Text = "-";
        StatsFooterLastLatency.Text = "-";
        StatsFooterAvgLatency.Text = "-";
    }

    private void ClearStats_Click(object sender, RoutedEventArgs e)
    {
        ClearLiveUpdateFreeze("Stats");
        _viewModel.ResetStats();
        RefreshLiveViews();
    }
}


