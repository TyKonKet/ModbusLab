using ModbusLab.Models;
using ModbusLab.Runtime;
using ModbusLab.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ModbusLab;

public partial class MainWindow
{
    private void AddReaction_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || !CommitGridEdit(ReactionsGrid))
        {
            return;
        }

        var rule = CreateReactionRule(runtime);
        if (!ShowReactionEditor("New reaction", rule))
        {
            return;
        }

        runtime.Profile.WriteReactionRules.Add(rule);
        _viewModel.SaveNow();
        RefreshGridAfterCollectionMutation(ReactionsGrid);
        ReactionsGrid.SelectedItem = rule;
        RefreshLiveViews();
    }

    private void ReactionsContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        var selected = ReactionsGrid.SelectedItems.OfType<WriteReactionRule>().ToList();
        var all = SelectedRuntime?.Profile.WriteReactionRules ?? Enumerable.Empty<WriteReactionRule>();
        EditReactionMenuItem.IsEnabled = selected.Count == 1;
        ResetSelectedReactionHitsMenuItem.IsEnabled = selected.Any(x => x.HitCount > 0 || x.LastHit.HasValue);
        ResetAllReactionHitsMenuItem.IsEnabled = all.Any(x => x.HitCount > 0 || x.LastHit.HasValue);
        DeleteReactionMenuItem.IsEnabled = selected.Count > 0;
    }

    private void ReactionTriggerScopeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSettings || SelectedRuntime is not { } runtime)
        {
            return;
        }

        runtime.Profile.ReactionTriggerScope = ParseReactionTriggerScope(ReactionTriggerScopeCombo.SelectedItem?.ToString());
        _viewModel.SaveNow(createBackup: false);
    }

    private void ReactionsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is not null)
        {
            EditReaction_Click(sender, e);
        }
    }

    private void EditReaction_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is null || ReactionsGrid.SelectedItem is not WriteReactionRule rule)
        {
            return;
        }

        var hitCount = rule.HitCount;
        var lastHit = rule.LastHit;
        if (!ShowReactionEditor("Edit reaction", rule))
        {
            return;
        }

        rule.HitCount = hitCount;
        rule.LastHit = lastHit;
        _viewModel.SaveNow();
        RefreshGridAfterCollectionMutation(ReactionsGrid);
        RefreshReactionFooter();
        RefreshLiveViews();
    }

    private bool ShowReactionEditor(string title, WriteReactionRule rule)
    {
        var dialog = new ReactionEditorWindow(title, rule, SelectedRuntime?.Profile.WatchItems)
        {
            Owner = this
        };

        ApplyReactionEditorWindowPlacement(dialog);
        dialog.Closing += (_, _) => SaveReactionEditorWindowPlacement(dialog);
        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        ApplyReactionRule(rule, dialog.Rule);
        return true;
    }

    private static void ApplyReactionRule(WriteReactionRule target, WriteReactionRule source)
    {
        target.Enabled = source.Enabled;
        target.Name = source.Name;
        target.TriggerKind = source.TriggerKind;
        target.TriggerArea = source.TriggerArea;
        target.TriggerAddress = source.TriggerAddress;
        target.TriggerWatchName = source.TriggerWatchName;
        target.MatchOperator = source.MatchOperator;
        target.MatchValue = source.MatchValue;
        target.Action = source.Action;
        target.TargetKind = source.TargetKind;
        target.TargetArea = source.TargetArea;
        target.TargetAddress = source.TargetAddress;
        target.TargetWatchName = source.TargetWatchName;
        target.Value = source.Value;
        target.DelayMs = source.DelayMs;
    }

    private void ApplyReactionEditorWindowPlacement(Window window)
    {
        var state = _viewModel.Project.UiState;
        WindowPlacementService.Apply(
            window,
            state.ReactionEditorWindowPlacementSaved,
            state.ReactionEditorWindowLeft,
            state.ReactionEditorWindowTop,
            state.ReactionEditorWindowWidth,
            state.ReactionEditorWindowHeight,
            760,
            720);
    }

    private void SaveReactionEditorWindowPlacement(Window window)
    {
        if (!WindowPlacementService.TryCapture(window, out var bounds))
        {
            return;
        }

        var state = _viewModel.Project.UiState;
        state.ReactionEditorWindowLeft = bounds.Left;
        state.ReactionEditorWindowTop = bounds.Top;
        state.ReactionEditorWindowWidth = Math.Max(window.MinWidth, bounds.Width);
        state.ReactionEditorWindowHeight = Math.Max(window.MinHeight, bounds.Height);
        state.ReactionEditorWindowPlacementSaved = true;
        _viewModel.SaveNow(createBackup: false);
    }

    private void ReactionsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshReactionFooter();
    }

    private void ReactionsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (GetColumnKey(e.Column) == nameof(WriteReactionRule.Enabled))
        {
            Dispatcher.BeginInvoke(() =>
            {
                RefreshReactionFooter();
                _viewModel.SaveNow(createBackup: false);
            }, DispatcherPriority.Background);
        }
    }

    private void RefreshReactionFooter()
    {
        var selected = ReactionsGrid.SelectedItems.OfType<WriteReactionRule>().ToList();
        if (selected.Count == 0)
        {
            ClearReactionFooter();
            return;
        }

        if (selected.Count > 1)
        {
            ReactionFooterStatusDot.Fill = selected.Any(x => x.Enabled) ? Brushes.LimeGreen : Brushes.Gray;
            ReactionFooterTitle.Text = $"{selected.Count} reactions selected";
            ReactionFooterEnabledBadge.Text = $"{selected.Count(x => x.Enabled)} enabled / {selected.Count(x => !x.Enabled)} disabled";
            ReactionFooterActionBadge.Text = $"{selected.Select(x => x.Action).Distinct().Count()} actions";
            ReactionFooterTriggerArea.Text = $"{selected.Select(x => x.Trigger).Distinct().Count()} triggers";
            ReactionFooterTriggerAddress.Text = $"{selected.Count(x => !string.IsNullOrWhiteSpace(x.MatchValue))} filtered";
            ReactionFooterTarget.Text = "mixed";
            ReactionFooterValue.Text = $"{selected.Select(x => x.Value).Distinct().Count()} values";
            ReactionFooterHits.Text = selected.Sum(x => x.HitCount).ToString("N0");
            ReactionFooterLastHit.Text = DisplayOrFallback(
                selected.Where(x => x.LastHit.HasValue)
                    .OrderByDescending(x => x.LastHit)
                    .Select(x => x.LastHitDisplay)
                    .FirstOrDefault());
            return;
        }

        var rule = selected[0];
        ReactionFooterStatusDot.Fill = rule.Enabled ? Brushes.LimeGreen : Brushes.Gray;
        ReactionFooterTitle.Text = rule.Name;
        ReactionFooterEnabledBadge.Text = rule.Enabled ? "Enabled" : "Disabled";
        ReactionFooterActionBadge.Text = rule.Action.ToString();
        ReactionFooterTriggerArea.Text = rule.Trigger;
        ReactionFooterTriggerAddress.Text = rule.MatchDescription;
        ReactionFooterTarget.Text = rule.Target;
        ReactionFooterValue.Text = DisplayOrFallback(rule.Value);
        ReactionFooterHits.Text = rule.HitCount.ToString("N0");
        ReactionFooterLastHit.Text = DisplayOrFallback(rule.LastHitDisplay);
    }

    private void ClearReactionFooter()
    {
        ReactionFooterStatusDot.Fill = Brushes.Gray;
        ReactionFooterTitle.Text = "No reaction selected";
        ReactionFooterEnabledBadge.Text = "No selection";
        ReactionFooterActionBadge.Text = "-";
        ReactionFooterTriggerArea.Text = "-";
        ReactionFooterTriggerAddress.Text = "-";
        ReactionFooterTarget.Text = "-";
        ReactionFooterValue.Text = "-";
        ReactionFooterHits.Text = "-";
        ReactionFooterLastHit.Text = "-";
    }

    private void DeleteReaction_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || !CommitGridEdit(ReactionsGrid))
        {
            return;
        }

        var selected = ReactionsGrid.SelectedItems.OfType<WriteReactionRule>().ToList();
        if (selected.Count == 0)
        {
            return;
        }

        foreach (var rule in selected)
        {
            runtime.Profile.WriteReactionRules.Remove(rule);
        }

        _viewModel.SaveNow();
        RefreshGridAfterCollectionMutation(ReactionsGrid);
        RefreshLiveViews();
    }

    private void ResetSelectedReactionHits_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is null || !CommitGridEdit(ReactionsGrid))
        {
            return;
        }

        var selected = ReactionsGrid.SelectedItems.OfType<WriteReactionRule>().ToList();
        if (selected.Count == 0)
        {
            return;
        }

        foreach (var rule in selected)
        {
            rule.HitCount = 0;
            rule.LastHit = null;
        }

        _viewModel.SaveNow(createBackup: false);
        RefreshGridAfterCollectionMutation(ReactionsGrid);
        RefreshReactionFooter();
    }

    private void ResetAllReactionHits_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || !CommitGridEdit(ReactionsGrid))
        {
            return;
        }

        foreach (var rule in runtime.Profile.WriteReactionRules)
        {
            rule.HitCount = 0;
            rule.LastHit = null;
        }

        _viewModel.SaveNow(createBackup: false);
        RefreshGridAfterCollectionMutation(ReactionsGrid);
        RefreshReactionFooter();
    }

    private WriteReactionRule CreateReactionRule(ServerRuntime runtime)
    {
        var rule = _viewModel.Project.UseLastRecordValuesForNewRows && GetNewRecordTemplate<WriteReactionRule>(ReactionsGrid, runtime.Profile.WriteReactionRules) is { } source
            ? source.Clone()
            : new WriteReactionRule();
        rule.Name = $"Reaction {runtime.Profile.WriteReactionRules.Count + 1}";
        rule.Enabled = false;
        return rule;
    }

    private static string FormatReactionTriggerScope(WriteReactionTriggerScope scope)
    {
        return scope switch
        {
            WriteReactionTriggerScope.ClientAndLocalWrites => "Client and local writes",
            WriteReactionTriggerScope.ClientAndLocalWritesWhenRunning => "Client and local writes while running",
            _ => "Client writes only"
        };
    }

    private static WriteReactionTriggerScope ParseReactionTriggerScope(string? value)
    {
        return value switch
        {
            "Client and local writes" => WriteReactionTriggerScope.ClientAndLocalWrites,
            "Client and local writes while running" => WriteReactionTriggerScope.ClientAndLocalWritesWhenRunning,
            _ => WriteReactionTriggerScope.ClientWritesOnly
        };
    }
}


