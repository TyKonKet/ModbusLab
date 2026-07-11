using ModbusLab.Models;
using ModbusLab.Runtime;
using ModbusLab.ViewModels;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ModbusLab;

public partial class MainWindow
{
    private void RefreshDiagnostics(ServerRuntime runtime, ServerMetricsSnapshot metrics, LiveViewSnapshot snapshot)
    {
        var configurationIssues = _viewModel.ProjectWarnings.Count;
        var saveIssues = string.IsNullOrWhiteSpace(_viewModel.LastSaveError) ? 0 : 1;
        var issueCount = metrics.Errors + metrics.Exceptions + configurationIssues + saveIssues;
        DiagnosticsHeaderDot.Fill = issueCount > 0 || !string.IsNullOrWhiteSpace(runtime.Server.LastError)
            ? (Brush)FindResource("SystemFillColorCautionBrush")
            : runtime.Server.IsRunning
                ? Brushes.LimeGreen
                : Brushes.Gray;

        DiagServerTile.Value = runtime.Server.IsRunning ? "Running" : "Stopped";
        DiagSimulationTile.Value = runtime.Simulator.IsRunning ? "Running" : runtime.SimulationRequested ? "Armed" : "Stopped";
        DiagTrafficTile.Value = $"{snapshot.Rps:N1} rps";
        DiagRequestsTile.Value = metrics.Requests.ToString("N0");
        DiagIssuesTile.Value = issueCount.ToString("N0");
        DiagLastErrorTile.Value = string.IsNullOrWhiteSpace(runtime.Server.LastError) ? "None" : "Present";
        DiagRulesTile.Value = (runtime.Profile.SimulationRules.Count + runtime.Profile.FaultRules.Count + runtime.Profile.WriteReactionRules.Count).ToString("N0");
        DiagWatchesTile.Value = runtime.Profile.WatchItems.Count.ToString("N0");

        DiagnosticsEndpointText.Text = $"{runtime.Profile.Endpoint}, unit {DisplayOrFallback(runtime.Profile.UnitId?.ToString(CultureInfo.InvariantCulture))}";
        DiagnosticsClientsText.Text = $"{metrics.ActiveClients:N0} active / {metrics.TotalConnections:N0} total";
        DiagnosticsTrafficText.Text = $"{metrics.Requests:N0} requests, in {FormatBytes(snapshot.InRate)}/s, out {FormatBytes(snapshot.OutRate)}/s";
        DiagnosticsLatencyText.Text = $"last {FormatLatency(metrics.LastLatencyMs)}, avg {FormatLatency(metrics.AverageLatencyMs)}";
        var diagnosticErrors = new[]
        {
            runtime.Server.LastError,
            string.IsNullOrWhiteSpace(_viewModel.LastSaveError) ? null : $"Save: {_viewModel.LastSaveError}",
            configurationIssues == 0 ? null : $"Configuration: {configurationIssues} warning(s)"
        }.Where(value => !string.IsNullOrWhiteSpace(value));
        DiagnosticsErrorText.Text = DisplayOrFallback(string.Join(" | ", diagnosticErrors));
    }

    private void RunSelfTest_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime)
        {
            DiagnosticsSelfTestText.Text = "No server selected.";
            DiagnosticsSelfTestBadgeText.Text = "Blocked";
            DiagnosticsSelfTestBadge.SetResourceReference(Border.BackgroundProperty, "SystemFillColorCautionBackgroundBrush");
            return;
        }

        var store = runtime.Store;
        var memoryOk = store is not null && store.GetSize(MemoryArea.HoldingRegisters) > 0 && store.GetSize(MemoryArea.Coils) > 0;
        var checks = new List<(string Name, bool Ok, string Detail)>
        {
            ("Runtime", runtime.Server is not null && store is not null, "Server runtime and data store are available."),
            ("Endpoint", runtime.Profile.Port is > 0 and <= 65535 && !string.IsNullOrWhiteSpace(runtime.Profile.BindAddress), $"{runtime.Profile.BindAddress}:{runtime.Profile.Port}"),
            ("Memory", memoryOk, "Memory areas report valid sizes."),
            ("Logging", runtime.Profile.LogCapacity >= 100, $"Log capacity {runtime.Profile.LogCapacity}."),
            ("Automation", runtime.Profile.SimulationRules.All(x => x.Count > 0 && x.PeriodMs > 0), "Simulation rules have positive count and period."),
            ("Configuration", _viewModel.ProjectWarnings.Count == 0, _viewModel.ProjectWarnings.Count == 0
                ? "Shared domain validation passed."
                : string.Join("; ", _viewModel.ProjectWarnings.Take(5).Select(issue => $"{issue.Field}: {issue.Message}"))),
            ("Persistence", string.IsNullOrWhiteSpace(_viewModel.LastSaveError), string.IsNullOrWhiteSpace(_viewModel.LastSaveError)
                ? "No save errors are active."
                : _viewModel.LastSaveError)
        };

        var failed = checks.Where(x => !x.Ok).ToList();
        DiagnosticsSelfTestBadgeText.Text = failed.Count == 0 ? "Passed" : $"{failed.Count} failed";
        DiagnosticsSelfTestBadge.SetResourceReference(
            Border.BackgroundProperty,
            failed.Count == 0 ? "SystemFillColorSuccessBackgroundBrush" : "SystemFillColorCautionBackgroundBrush");
        DiagnosticsSelfTestText.Text = string.Join(Environment.NewLine, checks.Select(x => $"{(x.Ok ? "OK" : "FAIL")}   {x.Name}: {x.Detail}"));
        DiagIssuesTile.Value = failed.Count == 0 ? "0" : failed.Count.ToString(CultureInfo.InvariantCulture);
    }
}


