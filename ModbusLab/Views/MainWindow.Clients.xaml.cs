using ModbusLab.Runtime;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ModbusLab;

public partial class MainWindow
{
    private void ClientsContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        var selected = ClientsGrid.SelectedItems.OfType<ClientSnapshot>().ToList();
        DisconnectSelectedClientsMenuItem.IsEnabled = selected.Any(x => x.Active);
        ClearSelectedInactiveClientsMenuItem.IsEnabled = selected.Any(x => !x.Active);
        ClearInactiveClientsMenuItem.IsEnabled = _viewModel.ClientRows.Any(x => !x.Active);
    }

    private void DisconnectSelectedClients_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime)
        {
            return;
        }

        foreach (var client in ClientsGrid.SelectedItems.OfType<ClientSnapshot>().Where(x => x.Active).ToList())
        {
            runtime.Server.DisconnectClient(client.Key);
        }

        ClearLiveUpdateFreeze("Clients");
        RefreshLiveViews();
    }

    private void ClearInactiveClients_Click(object sender, RoutedEventArgs e)
    {
        ClearLiveUpdateFreeze("Clients");
        SelectedRuntime?.Server.ClearInactiveClients();
        RefreshLiveViews();
    }

    private void ClearSelectedInactiveClients_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime)
        {
            return;
        }

        var keys = ClientsGrid.SelectedItems
            .OfType<ClientSnapshot>()
            .Where(x => !x.Active)
            .Select(x => x.Key)
            .ToList();
        if (keys.Count == 0)
        {
            return;
        }

        ClearLiveUpdateFreeze("Clients");
        runtime.Server.ClearInactiveClients(keys);
        RefreshLiveViews();
    }

    private void ClientsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshClientFooter();
    }

    private void RefreshClientFooter()
    {
        var selected = ClientsGrid.SelectedItems.OfType<ClientSnapshot>().ToList();
        if (selected.Count == 0)
        {
            ClearClientFooter();
            return;
        }

        if (selected.Count > 1)
        {
            ClientFooterTitle.Text = $"{selected.Count} clients selected";
            ClientFooterStatusDot.Fill = Brushes.LimeGreen;
            ClientFooterStateBadge.Text = $"{selected.Count(x => x.Active)} active";
            ClientFooterRequestsBadge.Text = $"{selected.Sum(x => x.Requests):N0} requests";
            ClientFooterErrorsBadge.Text = $"{selected.Sum(x => x.Errors):N0} errors";
            ClientFooterInValue.Text = FormatBytes(selected.Sum(x => x.BytesIn));
            ClientFooterInRate.Text = $"{FormatBytes(selected.Sum(x => x.InRateBytes))}/s";
            ClientFooterOutValue.Text = FormatBytes(selected.Sum(x => x.BytesOut));
            ClientFooterOutRate.Text = $"{FormatBytes(selected.Sum(x => x.OutRateBytes))}/s";
            ClientFooterLastLatency.Text = "n/a";
            ClientFooterAvgLatency.Text = FormatLatency(selected.Where(x => x.AverageLatencyMs > 0).Select(x => x.AverageLatencyMs).DefaultIfEmpty(0).Average());
            ClientFooterConnected.Text = "mixed";
            ClientFooterSeen.Text = FormatClientTimestamp(selected.Max(x => x.LastSeenAt));
            return;
        }

        var client = selected[0];
        ClientFooterTitle.Text = client.Key;
        ClientFooterStatusDot.Fill = client.Active ? Brushes.LimeGreen : Brushes.Gray;
        ClientFooterStateBadge.Text = client.Active ? "Active" : "Inactive";
        ClientFooterRequestsBadge.Text = $"{client.Requests:N0} requests";
        ClientFooterErrorsBadge.Text = $"{client.Errors:N0} errors";
        ClientFooterInValue.Text = client.In;
        ClientFooterInRate.Text = client.InRate;
        ClientFooterOutValue.Text = client.Out;
        ClientFooterOutRate.Text = client.OutRate;
        ClientFooterLastLatency.Text = DisplayOrFallback(client.LastLatency);
        ClientFooterAvgLatency.Text = DisplayOrFallback(client.AvgLatency);
        ClientFooterConnected.Text = client.Connected;
        ClientFooterSeen.Text = client.LastSeen;
    }

    private void ClearClientFooter()
    {
        ClientFooterTitle.Text = "No client selected";
        ClientFooterStatusDot.Fill = Brushes.Gray;
        ClientFooterStateBadge.Text = "No selection";
        ClientFooterRequestsBadge.Text = "-";
        ClientFooterErrorsBadge.Text = "-";
        ClientFooterInValue.Text = "-";
        ClientFooterInRate.Text = "-";
        ClientFooterOutValue.Text = "-";
        ClientFooterOutRate.Text = "-";
        ClientFooterLastLatency.Text = "-";
        ClientFooterAvgLatency.Text = "-";
        ClientFooterConnected.Text = "-";
        ClientFooterSeen.Text = "-";
    }
}


