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
    private void AddFaultRule_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || !CommitGridEdit(FaultGrid))
        {
            return;
        }

        var rule = CreateFaultRule(runtime);
        if (!ShowFaultRuleEditor("New rule", rule))
        {
            return;
        }

        runtime.Profile.FaultRules.Add(rule);
        _viewModel.SaveNow();
        RefreshGridAfterCollectionMutation(FaultGrid);
        FaultGrid.SelectedItem = rule;
        RefreshLiveViews();
    }

    private void FaultContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        var selected = FaultGrid.SelectedItems.OfType<FaultRule>().ToList();
        var all = SelectedRuntime?.Profile.FaultRules ?? Enumerable.Empty<FaultRule>();
        EditFaultRuleMenuItem.IsEnabled = selected.Count == 1;
        ResetSelectedFaultHitsMenuItem.IsEnabled = selected.Any(HasFaultRuntimeState);
        ResetAllFaultHitsMenuItem.IsEnabled = all.Any(HasFaultRuntimeState);
        DeleteFaultRuleMenuItem.IsEnabled = selected.Count > 0;
    }

    private void FaultGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshRulesFooter();
    }

    private void FaultGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is not null)
        {
            EditFaultRule_Click(sender, e);
        }
    }

    private void FaultGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (GetColumnKey(e.Column) == nameof(FaultRule.Enabled))
        {
            Dispatcher.BeginInvoke(() =>
            {
                RefreshRulesFooter();
                _viewModel.SaveNow(createBackup: false);
            }, DispatcherPriority.Background);
        }
    }

    private void EditFaultRule_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is null || FaultGrid.SelectedItem is not FaultRule rule)
        {
            return;
        }

        var hitCount = rule.HitCount;
        var lastHit = rule.LastHit;
        if (!ShowFaultRuleEditor("Edit rule", rule))
        {
            return;
        }

        rule.HitCount = hitCount;
        rule.LastHit = lastHit;
        _viewModel.SaveNow();
        RefreshGridAfterCollectionMutation(FaultGrid);
        RefreshRulesFooter();
        RefreshLiveViews();
    }

    private void DeleteFaultRule_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || !CommitGridEdit(FaultGrid))
        {
            return;
        }

        var selected = FaultGrid.SelectedItems.OfType<FaultRule>().ToList();
        if (selected.Count == 0)
        {
            return;
        }

        foreach (var rule in selected)
        {
            runtime.Profile.FaultRules.Remove(rule);
        }

        _viewModel.SaveNow();
        RefreshGridAfterCollectionMutation(FaultGrid);
        RefreshRulesFooter();
        RefreshLiveViews();
    }

    private void ResetSelectedFaultHits_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is null || !CommitGridEdit(FaultGrid))
        {
            return;
        }

        var selected = FaultGrid.SelectedItems.OfType<FaultRule>().ToList();
        if (selected.Count == 0)
        {
            return;
        }

        foreach (var rule in selected)
        {
            ResetFaultRuntimeState(rule);
        }

        _viewModel.SaveNow(createBackup: false);
        RefreshGridAfterCollectionMutation(FaultGrid);
        RefreshRulesFooter();
    }

    private void ResetAllFaultHits_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || !CommitGridEdit(FaultGrid))
        {
            return;
        }

        foreach (var rule in runtime.Profile.FaultRules)
        {
            ResetFaultRuntimeState(rule);
        }

        _viewModel.SaveNow(createBackup: false);
        RefreshGridAfterCollectionMutation(FaultGrid);
        RefreshRulesFooter();
    }

    private bool ShowFaultRuleEditor(string title, FaultRule rule)
    {
        var dialog = new FaultRuleEditorWindow(title, rule)
        {
            Owner = this
        };

        ApplyFaultEditorWindowPlacement(dialog);
        dialog.Closing += (_, _) => SaveFaultEditorWindowPlacement(dialog);
        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        ApplyFaultRule(rule, dialog.Rule);
        NormalizeFaultRule(rule);
        return true;
    }

    private static void ApplyFaultRule(FaultRule target, FaultRule source)
    {
        target.Enabled = source.Enabled;
        target.Name = source.Name;
        target.FunctionCode = source.FunctionCode;
        target.StartAddress = source.StartAddress;
        target.EndAddress = source.EndAddress;
        target.DelayMs = source.DelayMs;
        target.ExceptionCode = source.ExceptionCode;
        target.DropConnection = source.DropConnection;
    }

    private void ApplyFaultEditorWindowPlacement(Window window)
    {
        var state = _viewModel.Project.UiState;
        WindowPlacementService.Apply(
            window,
            state.FaultEditorWindowPlacementSaved,
            state.FaultEditorWindowLeft,
            state.FaultEditorWindowTop,
            state.FaultEditorWindowWidth,
            state.FaultEditorWindowHeight,
            660,
            620);
    }

    private void SaveFaultEditorWindowPlacement(Window window)
    {
        if (!WindowPlacementService.TryCapture(window, out var bounds))
        {
            return;
        }

        var state = _viewModel.Project.UiState;
        state.FaultEditorWindowLeft = bounds.Left;
        state.FaultEditorWindowTop = bounds.Top;
        state.FaultEditorWindowWidth = Math.Max(window.MinWidth, bounds.Width);
        state.FaultEditorWindowHeight = Math.Max(window.MinHeight, bounds.Height);
        state.FaultEditorWindowPlacementSaved = true;
        _viewModel.SaveNow(createBackup: false);
    }

    private void RefreshRulesFooter()
    {
        var selected = FaultGrid.SelectedItems.OfType<FaultRule>().ToList();
        if (selected.Count == 0)
        {
            ClearRulesFooter();
            return;
        }

        if (selected.Count > 1)
        {
            RulesFooterStatusDot.Fill = selected.Any(x => x.Enabled) ? Brushes.LimeGreen : Brushes.Gray;
            RulesFooterTitle.Text = $"{selected.Count} rules selected";
            RulesFooterEnabledBadge.Text = $"{selected.Count(x => x.Enabled)} enabled / {selected.Count(x => !x.Enabled)} disabled";
            RulesFooterEffectBadge.Text = $"{selected.Select(x => x.EffectDisplay).Distinct().Count()} effects";
            RulesFooterFunction.Text = $"{selected.Select(x => x.FunctionDisplay).Distinct().Count()} functions";
            RulesFooterRange.Text = "mixed";
            RulesFooterDelay.Text = "mixed";
            RulesFooterException.Text = $"{selected.Count(x => x.ExceptionCode > 0)} exceptions";
            RulesFooterDrop.Text = $"{selected.Count(x => x.DropConnection)} drops";
            RulesFooterHits.Text = selected.Sum(x => x.HitCount).ToString("N0");
            RulesFooterLastHit.Text = DisplayOrFallback(
                selected.Where(x => x.LastHit.HasValue)
                    .OrderByDescending(x => x.LastHit)
                    .Select(x => x.LastHitDisplay)
                    .FirstOrDefault());
            return;
        }

        var rule = selected[0];
        RulesFooterStatusDot.Fill = rule.Enabled ? Brushes.LimeGreen : Brushes.Gray;
        RulesFooterTitle.Text = rule.Name;
        RulesFooterEnabledBadge.Text = rule.Enabled ? "Enabled" : "Disabled";
        RulesFooterEffectBadge.Text = rule.DropConnection ? "Drop" : rule.ExceptionCode > 0 ? "Exception" : rule.DelayMs > 0 ? "Delay" : "Match only";
        RulesFooterFunction.Text = rule.FunctionDisplay;
        RulesFooterRange.Text = rule.RangeDisplay;
        RulesFooterDelay.Text = rule.DelayMs > 0 ? $"{rule.DelayMs:N0} ms" : "None";
        RulesFooterException.Text = rule.DropConnection ? "n/a" : rule.ExceptionCode > 0 ? rule.ExceptionCode.ToString("00", CultureInfo.InvariantCulture) : "None";
        RulesFooterDrop.Text = rule.DropConnection ? "Yes" : "No";
        RulesFooterHits.Text = rule.HitCount.ToString("N0");
        RulesFooterLastHit.Text = DisplayOrFallback(rule.LastHitDisplay);
    }

    private void ClearRulesFooter()
    {
        RulesFooterStatusDot.Fill = Brushes.Gray;
        RulesFooterTitle.Text = "No rule selected";
        RulesFooterEnabledBadge.Text = "No selection";
        RulesFooterEffectBadge.Text = "-";
        RulesFooterFunction.Text = "-";
        RulesFooterRange.Text = "-";
        RulesFooterDelay.Text = "-";
        RulesFooterException.Text = "-";
        RulesFooterDrop.Text = "-";
        RulesFooterHits.Text = "-";
        RulesFooterLastHit.Text = "-";
    }

    private FaultRule CreateFaultRule(ServerRuntime runtime)
    {
        var rule = _viewModel.Project.UseLastRecordValuesForNewRows && GetNewRecordTemplate<FaultRule>(FaultGrid, runtime.Profile.FaultRules) is { } source
            ? source.Clone()
            : new FaultRule();
        rule.Name = $"Rule {runtime.Profile.FaultRules.Count + 1}";
        NormalizeFaultRule(rule);
        return rule;
    }

    private static bool HasFaultRuntimeState(FaultRule rule)
    {
        return rule.HitCount > 0 || rule.LastHit.HasValue;
    }

    private static void ResetFaultRuntimeState(FaultRule rule)
    {
        rule.HitCount = 0;
        rule.LastHit = null;
    }

    private static void NormalizeFaultRule(FaultRule rule)
    {
        rule.FunctionCode = Math.Clamp(rule.FunctionCode, 0, 255);
        rule.StartAddress = Math.Clamp(rule.StartAddress, 0, 9999);
        rule.EndAddress = Math.Clamp(rule.EndAddress, 0, 9999);
        if (rule.EndAddress < rule.StartAddress)
        {
            (rule.StartAddress, rule.EndAddress) = (rule.EndAddress, rule.StartAddress);
        }

        rule.DelayMs = Math.Clamp(rule.DelayMs, 0, 600_000);
        rule.ExceptionCode = Math.Clamp(rule.ExceptionCode, 0, 255);
        if (rule.DropConnection)
        {
            rule.ExceptionCode = 0;
        }
    }
}


