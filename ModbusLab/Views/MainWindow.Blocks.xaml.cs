using ModbusLab.Runtime;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ModbusLab;

public partial class MainWindow
{
    private void ClearBlocks_Click(object sender, RoutedEventArgs e)
    {
        ClearLiveUpdateFreeze("Blocks");
        SelectedRuntime?.Server.ClearBlocks();
        RefreshLiveViews();
    }

    private void BlocksContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        ClearSelectedBlocksMenuItem.IsEnabled = BlocksGrid.SelectedItems.OfType<BlockAccessSnapshot>().Any();
        ClearAllBlocksMenuItem.IsEnabled = _viewModel.BlockRows.Count > 0;
    }

    private void ClearSelectedBlocks_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime)
        {
            return;
        }

        var keys = BlocksGrid.SelectedItems.OfType<BlockAccessSnapshot>().Select(x => x.Key).ToList();
        if (keys.Count == 0)
        {
            return;
        }

        ClearLiveUpdateFreeze("Blocks");
        runtime.Server.ClearBlocks(keys);
        RefreshLiveViews();
    }

    private void BlocksGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshBlockFooter();
    }

    private void RefreshBlockFooter()
    {
        var selected = BlocksGrid.SelectedItems.OfType<BlockAccessSnapshot>().ToList();
        if (selected.Count == 0)
        {
            ClearBlockFooter();
            return;
        }

        if (selected.Count > 1)
        {
            var access = selected.Select(x => x.Access).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var functions = selected.Select(x => x.FunctionCode).Distinct().ToList();
            var areas = selected.Select(x => x.Area).Distinct().ToList();

            BlockFooterTitle.Text = $"{selected.Count} blocks selected";
            BlockFooterAccessDot.SetResourceReference(
                Shape.FillProperty,
                access.Count == 1
                    ? GetModbusOperationBrushKey(access[0], functions.Count == 1 ? functions[0] : null, areas.Count == 1 ? areas[0] : null)
                    : "ModbusUnknownFunctionBrush");
            BlockFooterAccessBadge.Text = $"{selected.Count(x => x.Access == "Read")} read / {selected.Count(x => x.Access == "Write")} write";
            BlockFooterFunctionBadge.Text = $"{functions.Count} functions";
            BlockFooterRequestsBadge.Text = $"{selected.Sum(x => x.Requests):N0} requests";
            BlockFooterArea.Text = $"{areas.Count} areas";
            BlockFooterRange.Text = "mixed";
            BlockFooterAvg.Text = FormatLatency(selected.Where(x => x.AverageIntervalMs > 0).Select(x => x.AverageIntervalMs).DefaultIfEmpty(0).Average());
            BlockFooterMinMax.Text = "mixed";
            BlockFooterBytes.Text = FormatBytes(selected.Sum(x => x.Bytes));
            BlockFooterLastSeen.Text = FormatClientTimestamp(selected.Max(x => x.LastSeenAt));
            return;
        }

        var block = selected[0];
        BlockFooterTitle.Text = block.Client;
        BlockFooterAccessDot.SetResourceReference(
            Shape.FillProperty,
            GetModbusOperationBrushKey(block.Access, block.FunctionCode, block.Area));
        BlockFooterAccessBadge.Text = block.Access;
        BlockFooterFunctionBadge.Text = $"Function {block.FunctionCode}";
        BlockFooterRequestsBadge.Text = $"{block.Requests:N0} requests";
        BlockFooterArea.Text = ShortMemoryArea(block.Area);
        BlockFooterRange.Text = $"{block.Range}  ({block.Count:N0})";
        BlockFooterAvg.Text = DisplayOrFallback(block.AvgInterval);
        BlockFooterMinMax.Text = $"{DisplayOrFallback(block.MinInterval)} / {DisplayOrFallback(block.MaxInterval)}";
        BlockFooterBytes.Text = block.BytesDisplay;
        BlockFooterLastSeen.Text = block.LastSeen;
    }

    private void ClearBlockFooter()
    {
        BlockFooterTitle.Text = "No block selected";
        BlockFooterAccessDot.ClearValue(Shape.FillProperty);
        BlockFooterAccessDot.Fill = Brushes.Gray;
        BlockFooterAccessBadge.Text = "No selection";
        BlockFooterFunctionBadge.Text = "-";
        BlockFooterRequestsBadge.Text = "-";
        BlockFooterArea.Text = "-";
        BlockFooterRange.Text = "-";
        BlockFooterAvg.Text = "-";
        BlockFooterMinMax.Text = "-";
        BlockFooterBytes.Text = "-";
        BlockFooterLastSeen.Text = "-";
    }
}


