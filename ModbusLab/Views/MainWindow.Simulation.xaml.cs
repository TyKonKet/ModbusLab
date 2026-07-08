using ModbusLab.Models;
using ModbusLab.Runtime;
using ModbusLab.Services;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ModbusLab;

public partial class MainWindow
{
    private void StartSimulation_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime)
        {
            return;
        }

        _simulationRequested.Add(runtime.Profile.Id);
        ApplyRequestedSimulationState(runtime);
        RefreshLiveViews();
    }

    private void StopSimulation_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime)
        {
            return;
        }

        _simulationRequested.Remove(runtime.Profile.Id);
        runtime.Simulator.Stop();
        RefreshLiveViews();
    }

    private void AddSimulationRule_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || !CommitGridEdit(SimulationGrid))
        {
            return;
        }

        var rule = CreateSimulationRule(runtime);
        if (!ShowSimulationEditor("New simulation rule", rule))
        {
            return;
        }

        runtime.Profile.SimulationRules.Add(rule);
        _viewModel.SaveNow();
        RefreshGridAfterCollectionMutation(SimulationGrid);
        SimulationGrid.SelectedItem = rule;
        RefreshLiveViews();
    }

    private void SimulationContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        var selected = SimulationGrid.SelectedItems.OfType<SimulationRule>().ToList();
        var all = SelectedRuntime?.Profile.SimulationRules ?? Enumerable.Empty<SimulationRule>();
        EditSimulationRuleMenuItem.IsEnabled = selected.Count == 1;
        ResetSelectedSimulationHitsMenuItem.IsEnabled = selected.Any(HasSimulationRuntimeState);
        ResetAllSimulationHitsMenuItem.IsEnabled = all.Any(HasSimulationRuntimeState);
        DeleteSimulationRuleMenuItem.IsEnabled = selected.Count > 0;
    }

    private void SimulationGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshSimulationFooter();
    }

    private void SimulationGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is not null)
        {
            EditSimulationRule_Click(sender, e);
        }
    }

    private void SimulationGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (GetColumnKey(e.Column) == nameof(SimulationRule.Enabled))
        {
            Dispatcher.BeginInvoke(() =>
            {
                RefreshSimulationFooter();
                _viewModel.SaveNow(createBackup: false);
            }, DispatcherPriority.Background);
        }
    }

    private void DeleteSimulationRule_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || !CommitGridEdit(SimulationGrid))
        {
            return;
        }

        var selected = SimulationGrid.SelectedItems.OfType<SimulationRule>().ToList();
        if (selected.Count == 0)
        {
            return;
        }

        foreach (var rule in selected)
        {
            runtime.Profile.SimulationRules.Remove(rule);
        }

        _viewModel.SaveNow();
        RefreshGridAfterCollectionMutation(SimulationGrid);
        RefreshSimulationFooter();
        RefreshLiveViews();
    }

    private void ResetSelectedSimulationHits_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is null || !CommitGridEdit(SimulationGrid))
        {
            return;
        }

        var selected = SimulationGrid.SelectedItems.OfType<SimulationRule>().ToList();
        if (selected.Count == 0)
        {
            return;
        }

        foreach (var rule in selected)
        {
            ResetSimulationRuntimeState(rule);
        }

        _viewModel.SaveNow(createBackup: false);
        RefreshGridAfterCollectionMutation(SimulationGrid);
        RefreshSimulationFooter();
    }

    private void ResetAllSimulationHits_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || !CommitGridEdit(SimulationGrid))
        {
            return;
        }

        foreach (var rule in runtime.Profile.SimulationRules)
        {
            ResetSimulationRuntimeState(rule);
        }

        _viewModel.SaveNow(createBackup: false);
        RefreshGridAfterCollectionMutation(SimulationGrid);
        RefreshSimulationFooter();
    }

    private void EditSimulationRule_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is null || SimulationGrid.SelectedItem is not SimulationRule rule)
        {
            return;
        }

        if (!ShowSimulationEditor("Edit simulation rule", rule))
        {
            return;
        }

        _viewModel.SaveNow();
        RefreshGridAfterCollectionMutation(SimulationGrid);
        RefreshSimulationFooter();
        RefreshLiveViews();
    }

    private bool ShowSimulationEditor(string title, SimulationRule rule)
    {
        var dialog = new SimulationEditorWindow(title, rule, SelectedRuntime?.Profile.WatchItems)
        {
            Owner = this
        };

        ApplySimulationEditorWindowPlacement(dialog);
        dialog.Closing += (_, _) => SaveSimulationEditorWindowPlacement(dialog);
        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        ApplySimulationRule(rule, dialog.Rule);
        NormalizeSimulationRule(rule);
        return true;
    }

    private static void ApplySimulationRule(SimulationRule target, SimulationRule source)
    {
        target.Enabled = source.Enabled;
        target.TargetKind = source.TargetKind;
        target.TargetWatchName = source.TargetWatchName;
        target.Area = source.Area;
        target.StartAddress = source.StartAddress;
        target.Count = source.Count;
        target.Mode = source.Mode;
        target.PeriodMs = source.PeriodMs;
        target.Minimum = source.Minimum;
        target.Maximum = source.Maximum;
        target.Step = source.Step;
        target.BaseValue = source.BaseValue;
        target.NoiseAmplitude = source.NoiseAmplitude;
        target.DutyCyclePercent = source.DutyCyclePercent;
        target.PulseWidthMs = source.PulseWidthMs;
        target.InitialDelayMs = source.InitialDelayMs;
        target.DurationMs = source.DurationMs;
        target.MaxHits = source.MaxHits;
        target.PhaseOffsetMs = source.PhaseOffsetMs;
        target.JitterMs = source.JitterMs;
        ResetSimulationRuntimeState(target);
    }

    private void ApplySimulationEditorWindowPlacement(Window window)
    {
        var state = _viewModel.Project.UiState;
        WindowPlacementService.Apply(
            window,
            state.SimulationEditorWindowPlacementSaved,
            state.SimulationEditorWindowLeft,
            state.SimulationEditorWindowTop,
            state.SimulationEditorWindowWidth,
            state.SimulationEditorWindowHeight,
            940,
            700);
    }

    private void SaveSimulationEditorWindowPlacement(Window window)
    {
        if (!WindowPlacementService.TryCapture(window, out var bounds))
        {
            return;
        }

        var state = _viewModel.Project.UiState;
        state.SimulationEditorWindowLeft = bounds.Left;
        state.SimulationEditorWindowTop = bounds.Top;
        state.SimulationEditorWindowWidth = Math.Max(window.MinWidth, bounds.Width);
        state.SimulationEditorWindowHeight = Math.Max(window.MinHeight, bounds.Height);
        state.SimulationEditorWindowPlacementSaved = true;
        _viewModel.SaveNow(createBackup: false);
    }

    private SimulationRule CreateSimulationRule(ServerRuntime runtime)
    {
        return _viewModel.Project.UseLastRecordValuesForNewRows && GetNewRecordTemplate<SimulationRule>(SimulationGrid, runtime.Profile.SimulationRules) is { } source
            ? source.Clone()
            : new SimulationRule();
    }

    private static bool HasSimulationRuntimeState(SimulationRule rule)
    {
        return rule.HitCount > 0 || rule.LastUpdate.HasValue || rule.LastRunTick != 0;
    }

    private static void ResetSimulationRuntimeState(SimulationRule rule)
    {
        rule.HitCount = 0;
        rule.LastUpdate = null;
        rule.LastRunTick = 0;
        rule.NextRunTick = 0;
        rule.StartedTick = 0;
        rule.CurrentValue = 0;
        rule.CurrentDirection = 1;
        rule.LastValueDisplay = "";
        rule.LastError = "";
    }

    private static void NormalizeSimulationRules(ServerRuntime? runtime)
    {
        if (runtime is null)
        {
            return;
        }

        foreach (var rule in runtime.Profile.SimulationRules)
        {
            NormalizeSimulationRule(rule);
        }
    }

    private static void NormalizeSimulationRule(SimulationRule rule)
    {
        rule.StartAddress = Math.Clamp(rule.StartAddress, 0, 9999);
        rule.Count = Math.Clamp(rule.Count, 1, 10_000 - rule.StartAddress);
        rule.PeriodMs = Math.Clamp(rule.PeriodMs, 50, 600_000);
        rule.InitialDelayMs = Math.Clamp(rule.InitialDelayMs, 0, 600_000);
        rule.DurationMs = Math.Clamp(rule.DurationMs, 0, 600_000);
        rule.MaxHits = Math.Clamp(rule.MaxHits, 0, 1_000_000);
        rule.PhaseOffsetMs = Math.Clamp(rule.PhaseOffsetMs, 0, 600_000);
        rule.JitterMs = Math.Clamp(rule.JitterMs, 0, 600_000);
        rule.DutyCyclePercent = Math.Clamp(rule.DutyCyclePercent, 0, 100);
        rule.PulseWidthMs = Math.Clamp(rule.PulseWidthMs, 0, 600_000);
        rule.NoiseAmplitude = Math.Max(0, rule.NoiseAmplitude);
        if (rule.Area is MemoryArea.Coils or MemoryArea.DiscreteInputs &&
            rule.Mode is not SimulationMode.Disabled and not SimulationMode.Toggle and not SimulationMode.Constant and not SimulationMode.SquareWave and not SimulationMode.Pulse)
        {
            rule.Mode = SimulationMode.Toggle;
        }

        if (rule.Maximum < rule.Minimum)
        {
            (rule.Minimum, rule.Maximum) = (rule.Maximum, rule.Minimum);
        }

        if (rule.Step <= 0 && rule.Mode is SimulationMode.Counter or SimulationMode.Ramp)
        {
            rule.Step = 1;
        }
    }

    private void RefreshSimulationFooter()
    {
        var selected = SimulationGrid.SelectedItems.OfType<SimulationRule>().ToList();
        if (selected.Count == 0)
        {
            ClearSimulationFooter();
            return;
        }

        if (selected.Count > 1)
        {
            SimulationFooterStatusDot.Fill = selected.Any(x => x.Enabled) ? Brushes.LimeGreen : Brushes.Gray;
            SimulationFooterTitle.Text = $"{selected.Count} simulation rules selected";
            SimulationFooterEnabledBadge.Text = $"{selected.Count(x => x.Enabled)} enabled / {selected.Count(x => !x.Enabled)} disabled";
            SimulationFooterModeBadge.Text = $"{selected.Select(x => x.Mode).Distinct().Count()} modes";
            SimulationFooterArea.Text = $"{selected.Select(x => x.Area).Distinct().Count()} areas";
            SimulationFooterRange.Text = "mixed";
            SimulationFooterMinMax.Text = "mixed";
            SimulationFooterStep.Text = "mixed";
            SimulationFooterPeriod.Text = "mixed";
            SimulationFooterHits.Text = selected.Sum(x => x.HitCount).ToString("N0");
            SimulationFooterLastValue.Text = DisplayOrFallback(
                selected.Where(x => !string.IsNullOrWhiteSpace(x.LastValueDisplay))
                    .OrderByDescending(x => x.LastUpdate)
                    .Select(x => x.LastValueDisplay)
                    .FirstOrDefault());
            SimulationFooterLastUpdate.Text = DisplayOrFallback(
                selected.Where(x => x.LastUpdate.HasValue)
                    .OrderByDescending(x => x.LastUpdate)
                    .Select(x => x.LastUpdateDisplay)
                    .FirstOrDefault());
            SimulationFooterLastError.Text = DisplayOrFallback(
                selected.Where(x => !string.IsNullOrWhiteSpace(x.LastErrorDisplay))
                    .Select(x => x.LastErrorDisplay)
                    .FirstOrDefault());
            SimulationFooterLastError.Visibility = string.IsNullOrWhiteSpace(SimulationFooterLastError.Text) || SimulationFooterLastError.Text == "-"
                ? Visibility.Collapsed
                : Visibility.Visible;
            return;
        }

        var rule = selected[0];
        SimulationFooterStatusDot.Fill = rule.Enabled ? Brushes.LimeGreen : Brushes.Gray;
        SimulationFooterTitle.Text = rule.TargetDisplay;
        SimulationFooterEnabledBadge.Text = rule.Enabled ? "Enabled" : "Disabled";
        SimulationFooterModeBadge.Text = rule.Mode.ToString();
        SimulationFooterArea.Text = rule.TargetKind == SimulationTargetKind.Watch ? "Watch" : rule.Area.ToString();
        SimulationFooterRange.Text = FormatSimulationRange(rule);
        SimulationFooterMinMax.Text = $"{FormatNumber(rule.Minimum)} / {FormatNumber(rule.Maximum)}";
        SimulationFooterStep.Text = FormatNumber(rule.Step);
        SimulationFooterPeriod.Text = $"{rule.PeriodMs:N0} ms";
        SimulationFooterHits.Text = rule.HitCount.ToString("N0");
        SimulationFooterLastValue.Text = DisplayOrFallback(rule.LastValueDisplay);
        SimulationFooterLastUpdate.Text = DisplayOrFallback(rule.LastUpdateDisplay);
        SimulationFooterLastError.Text = DisplayOrFallback(rule.LastErrorDisplay);
        SimulationFooterLastError.Visibility = string.IsNullOrWhiteSpace(rule.LastErrorDisplay)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void ClearSimulationFooter()
    {
        SimulationFooterStatusDot.Fill = Brushes.Gray;
        SimulationFooterTitle.Text = "No simulation rule selected";
        SimulationFooterEnabledBadge.Text = "No selection";
        SimulationFooterModeBadge.Text = "-";
        SimulationFooterArea.Text = "-";
        SimulationFooterRange.Text = "-";
        SimulationFooterMinMax.Text = "-";
        SimulationFooterStep.Text = "-";
        SimulationFooterPeriod.Text = "-";
        SimulationFooterHits.Text = "-";
        SimulationFooterLastValue.Text = "-";
        SimulationFooterLastUpdate.Text = "-";
        SimulationFooterLastError.Text = "";
        SimulationFooterLastError.Visibility = Visibility.Collapsed;
    }

    private static string FormatSimulationRange(SimulationRule rule)
    {
        if (rule.TargetKind == SimulationTargetKind.Watch)
        {
            return string.IsNullOrWhiteSpace(rule.TargetWatchName) ? "-" : rule.TargetWatchName;
        }

        var count = Math.Max(1, rule.Count);
        return count == 1
            ? rule.StartAddress.ToString(CultureInfo.InvariantCulture)
            : $"{rule.StartAddress}..{rule.StartAddress + count - 1} ({count})";
    }

    private static string FormatNumber(double value)
    {
        return value.ToString("G7", CultureInfo.CurrentCulture);
    }

    private void RefreshSimulationStatus(ServerRuntime runtime)
    {
        ApplyRequestedSimulationState(runtime);
        var requested = _simulationRequested.Contains(runtime.Profile.Id);
        var running = runtime.Simulator.IsRunning;
        SimulationStatusDot.Fill = running ? Brushes.LimeGreen : Brushes.Gray;
        SimulationStatusText.Text = running
            ? "Simulation running"
            : requested
                ? "Simulation armed, waiting for server start"
                : "Simulation stopped";
        StartSimulationButton.IsEnabled = !requested;
        StopSimulationButton.IsEnabled = requested;
    }

    private void ApplyRequestedSimulationState(ServerRuntime runtime)
    {
        if (!_simulationRequested.Contains(runtime.Profile.Id))
        {
            runtime.Simulator.Stop();
            return;
        }

        if (runtime.Server.IsRunning)
        {
            runtime.Simulator.Start();
        }
        else
        {
            runtime.Simulator.Stop();
        }
    }
}


