using System.Windows;

namespace ModbusLab;

public partial class MainWindow
{
    private void NavigationItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Wpf.Ui.Controls.NavigationViewItem item)
        {
            SelectPage(item.TargetPageTag?.ToString() ?? item.Content?.ToString() ?? "Settings");
        }
    }

    private void SelectPage(string? pageKey, bool save = true)
    {
        pageKey = NormalizePageKey(pageKey);
        _selectedPageKey = pageKey;

        var pages = new Dictionary<string, FrameworkElement>
        {
            ["Settings"] = SettingsPage,
            ["Memory"] = MemoryPage,
            ["Clients"] = ClientsPage,
            ["Blocks"] = BlocksPage,
            ["Log"] = LogPage,
            ["Stats"] = StatsPage,
            ["Simulation"] = SimulationPage,
            ["Rules"] = RulesPage,
            ["Reactions"] = ReactionsPage,
            ["Watch"] = WatchGrid,
            ["Diagnostics"] = DiagnosticsPage
        };

        foreach (var (key, page) in pages)
        {
            page.Visibility = key == pageKey ? Visibility.Visible : Visibility.Collapsed;
        }

        foreach (var item in GetNavigationItems())
        {
            item.IsActive = string.Equals(item.TargetPageTag?.ToString(), pageKey, StringComparison.Ordinal);
        }

        if (save)
        {
            SaveUiState();
        }
    }

    private static string NormalizePageKey(string? pageKey)
    {
        var knownPages = new HashSet<string>(StringComparer.Ordinal)
        {
            "Settings",
            "Memory",
            "Clients",
            "Blocks",
            "Log",
            "Stats",
            "Simulation",
            "Rules",
            "Reactions",
            "Watch",
            "Diagnostics"
        };

        return !string.IsNullOrWhiteSpace(pageKey) && knownPages.Contains(pageKey) ? pageKey : "Memory";
    }

    private IEnumerable<Wpf.Ui.Controls.NavigationViewItem> GetNavigationItems()
    {
        yield return MemoryNavItem;
        yield return WatchNavItem;
        yield return SimulationNavItem;
        yield return ReactionsNavItem;
        yield return RulesNavItem;
        yield return ClientsNavItem;
        yield return BlocksNavItem;
        yield return LogNavItem;
        yield return StatsNavItem;
        yield return DiagnosticsNavItem;
    }
}

