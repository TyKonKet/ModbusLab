using ModbusLab.Models;
using ModbusLab.Services;
using ModbusLab.Validation;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace ModbusLab;

public partial class ReactionEditorWindow
{
    private const string SourceAddress = "Address";
    private const string SourceWatch = "Watch";
    private const string MatchAny = "Any written value";
    private const string MatchEquals = "Equals";
    private const string MatchNotEquals = "Different from";
    private const string MatchGreaterThan = "Greater than";
    private const string MatchGreaterOrEqual = "Greater than or equal";
    private const string MatchLessThan = "Less than";
    private const string MatchLessOrEqual = "Less than or equal";
    private const string BitOff = "OFF / false";
    private const string BitOn = "ON / true";
    private static readonly string[] SourceItems = [SourceAddress, SourceWatch];
    private static readonly WriteReactionAction[] NumericTargetActions =
    [
        WriteReactionAction.WriteValue,
        WriteReactionAction.ResetTrigger,
        WriteReactionAction.ToggleBit,
        WriteReactionAction.IncrementRegister
    ];
    private static readonly WriteReactionAction[] BoolTargetActions =
    [
        WriteReactionAction.WriteValue,
        WriteReactionAction.ResetTrigger,
        WriteReactionAction.ToggleBit
    ];
    private static readonly WriteReactionAction[] StringTargetActions =
    [
        WriteReactionAction.WriteValue,
        WriteReactionAction.ResetTrigger
    ];
    private static readonly Dictionary<string, WriteReactionMatchOperator?> MatchOperators = new(StringComparer.Ordinal)
    {
        [MatchAny] = null,
        [MatchEquals] = WriteReactionMatchOperator.Equals,
        [MatchNotEquals] = WriteReactionMatchOperator.NotEquals,
        [MatchGreaterThan] = WriteReactionMatchOperator.GreaterThan,
        [MatchGreaterOrEqual] = WriteReactionMatchOperator.GreaterOrEqual,
        [MatchLessThan] = WriteReactionMatchOperator.LessThan,
        [MatchLessOrEqual] = WriteReactionMatchOperator.LessOrEqual
    };
    private static readonly string[] NumericMatchOperatorItems =
    [
        MatchAny,
        MatchEquals,
        MatchNotEquals,
        MatchGreaterThan,
        MatchGreaterOrEqual,
        MatchLessThan,
        MatchLessOrEqual
    ];
    private static readonly string[] DiscreteMatchOperatorItems = [MatchAny, MatchEquals, MatchNotEquals];
    private readonly WatchItem[] _watches;

    public ReactionEditorWindow(string title, WriteReactionRule source, IEnumerable<WatchItem>? watches = null)
    {
        Rule = source.Clone();
        Rule.Enabled = source.Enabled;
        _watches = watches?.Select(x => x.Clone()).ToArray() ?? [];
        InitializeComponent();
        Title = title;
        ReactionTitleBar.Title = title;
        TriggerKindCombo.ItemsSource = SourceItems;
        TargetKindCombo.ItemsSource = SourceItems;
        TriggerWatchCombo.ItemsSource = _watches;
        TargetWatchCombo.ItemsSource = _watches;
        TriggerAreaCombo.ItemsSource = Enum.GetValues<MemoryArea>();
        TargetAreaCombo.ItemsSource = Enum.GetValues<MemoryArea>();
        MatchBitValueCombo.ItemsSource = new[] { BitOff, BitOn };
        ValueBitCombo.ItemsSource = new[] { BitOff, BitOn };
        LoadRule();
    }

    public WriteReactionRule Rule { get; }

    private void LoadRule()
    {
        NameText.Text = Rule.Name;
        EnabledSwitch.IsChecked = Rule.Enabled;
        TriggerKindCombo.SelectedItem = Rule.TriggerKind == WriteReactionEndpointKind.Watch ? SourceWatch : SourceAddress;
        TriggerWatchCombo.SelectedItem = FindWatch(Rule.TriggerWatchName);
        TriggerAreaCombo.SelectedItem = Rule.TriggerArea;
        TriggerAddressNumber.Value = Rule.TriggerAddress;
        LoadMatchValue();
        TargetKindCombo.SelectedItem = Rule.TargetKind == WriteReactionEndpointKind.Watch ? SourceWatch : SourceAddress;
        TargetWatchCombo.SelectedItem = FindWatch(Rule.TargetWatchName);
        TargetAreaCombo.SelectedItem = Rule.TargetArea;
        TargetAddressNumber.Value = Rule.TargetAddress;
        RefreshActionItems(Rule.Action);
        ActionCombo.SelectedItem = IsActionValidForTarget(Rule.Action) ? Rule.Action : WriteReactionAction.WriteValue;
        ValueNumber.Value = TryParseReactionDouble(Rule.Value, out var value) ? value : 0;
        ValueText.Text = Rule.Value;
        ValueBitCombo.SelectedItem = ParseBitValue(Rule.Value) ? BitOn : BitOff;
        DelayNumber.Value = Rule.DelayMs;
        UpdateTriggerState();
        UpdateMatchState();
        UpdateActionState();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateRule(out var validationMessage, out var focusTarget))
        {
            await ModernDialog.WarningAsync(this, "Invalid reaction", validationMessage);
            focusTarget?.Focus();
            return;
        }

        Rule.Name = string.IsNullOrWhiteSpace(NameText.Text) ? "Reaction" : NameText.Text.Trim();
        Rule.Enabled = EnabledSwitch.IsChecked == true;
        Rule.TriggerKind = IsTriggerWatchSource() ? WriteReactionEndpointKind.Watch : WriteReactionEndpointKind.Address;
        Rule.TriggerWatchName = (TriggerWatchCombo.SelectedItem as WatchItem)?.Name ?? "";
        Rule.TriggerArea = TriggerAreaCombo.SelectedItem is MemoryArea triggerArea ? triggerArea : MemoryArea.HoldingRegisters;
        Rule.TriggerAddress = ReadNumber(TriggerAddressNumber, 0, 9999);
        Rule.MatchOperator = GetSelectedMatchOperator() ?? WriteReactionMatchOperator.Equals;
        Rule.MatchValue = BuildMatchValue();
        Rule.Action = ActionCombo.SelectedItem is WriteReactionAction action ? action : WriteReactionAction.ResetTrigger;
        Rule.TargetKind = IsTargetWatchSource() ? WriteReactionEndpointKind.Watch : WriteReactionEndpointKind.Address;
        Rule.TargetWatchName = (TargetWatchCombo.SelectedItem as WatchItem)?.Name ?? "";
        Rule.TargetArea = TargetAreaCombo.SelectedItem is MemoryArea targetArea ? targetArea : MemoryArea.HoldingRegisters;
        Rule.TargetAddress = ReadNumber(TargetAddressNumber, 0, 9999);
        Rule.Value = BuildEffectValue();
        Rule.DelayMs = ReadNumber(DelayNumber, 0, 600_000);
        var domainValidation = DomainValidator.ValidateReaction(Rule, _watches);
        if (!domainValidation.IsValid)
        {
            var issue = domainValidation.Issues[0];
            await ModernDialog.WarningAsync(this, "Invalid reaction", issue.Message);
            Control domainFocusTarget = issue.Field switch
            {
                nameof(WriteReactionRule.TriggerWatchName) => TriggerWatchCombo,
                nameof(WriteReactionRule.TriggerAddress) => TriggerAddressNumber,
                nameof(WriteReactionRule.MatchValue) => MatchOperatorCombo,
                nameof(WriteReactionRule.MatchOperator) => MatchOperatorCombo,
                nameof(WriteReactionRule.TargetWatchName) => TargetWatchCombo,
                nameof(WriteReactionRule.TargetAddress) => TargetAddressNumber,
                nameof(WriteReactionRule.Action) => ActionCombo,
                nameof(WriteReactionRule.Value) => ValueNumber,
                nameof(WriteReactionRule.DelayMs) => DelayNumber,
                _ => NameText
            };
            domainFocusTarget.Focus();
            return;
        }

        Rule.Name = domainValidation.NormalizedValue.Name;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void TriggerKindCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateTriggerState();
        RefreshMatchOperatorItems();
        UpdateMatchState();
    }

    private void TargetKindCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshActionItems(ActionCombo.SelectedItem is WriteReactionAction action ? action : null);
        UpdateActionState();
    }

    private void TriggerWatchCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshMatchOperatorItems();
        UpdateMatchState();
    }

    private void TargetWatchCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshActionItems(ActionCombo.SelectedItem is WriteReactionAction action ? action : null);
        UpdateActionState();
    }

    private void TargetAreaCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshActionItems(ActionCombo.SelectedItem is WriteReactionAction action ? action : null);
        UpdateActionState();
    }

    private void ActionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateActionState();
    }

    private void MatchOperatorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateMatchState();
    }

    private void TriggerAreaCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshMatchOperatorItems();
        UpdateMatchState();
    }

    private void LoadMatchValue()
    {
        RefreshMatchOperatorItems();
        if (string.IsNullOrWhiteSpace(Rule.MatchValue))
        {
            MatchOperatorCombo.SelectedItem = MatchAny;
            MatchValueNumber.Value = 0;
            MatchBitValueCombo.SelectedItem = BitOff;
            MatchStringValueText.Text = "";
            return;
        }

        SelectMatchOperator(Rule.MatchOperator);
        if (IsDiscreteTrigger())
        {
            MatchBitValueCombo.SelectedItem = ParseBitValue(Rule.MatchValue) ? BitOn : BitOff;
            return;
        }

        if (IsStringTrigger())
        {
            MatchStringValueText.Text = Rule.MatchValue;
            return;
        }

        if (IsFloatingTrigger())
        {
            MatchValueNumber.Value = TryParseReactionDouble(Rule.MatchValue, out var floatingValue) ? floatingValue : 0;
            return;
        }

        MatchValueNumber.Value = TryParseReactionNumber(Rule.MatchValue, out var value) ? value : 0;
    }

    private string BuildMatchValue()
    {
        if (GetSelectedMatchOperator() is null)
        {
            return "";
        }

        if (IsDiscreteTrigger())
        {
            return string.Equals(MatchBitValueCombo.SelectedItem?.ToString(), BitOn, StringComparison.Ordinal) ? "true" : "false";
        }

        if (IsStringTrigger())
        {
            return MatchStringValueText.Text ?? "";
        }

        if (IsFloatingTrigger())
        {
            return ReadDouble(MatchValueNumber).ToString(CultureInfo.InvariantCulture);
        }

        return ReadNumber(MatchValueNumber, 0, 65535).ToString(CultureInfo.InvariantCulture);
    }

    private string BuildEffectValue()
    {
        if (IsBoolTarget())
        {
            return string.Equals(ValueBitCombo.SelectedItem?.ToString(), BitOn, StringComparison.Ordinal) ? "true" : "false";
        }

        if (IsStringTarget())
        {
            return ValueText.Text ?? "";
        }

        if (IsFloatingTarget())
        {
            return ReadDouble(ValueNumber).ToString(CultureInfo.InvariantCulture);
        }

        return ReadNumber(ValueNumber, 0, 65535).ToString(CultureInfo.InvariantCulture);
    }

    private void UpdateTriggerState()
    {
        var watch = IsTriggerWatchSource();
        TriggerWatchLabel.IsEnabled = watch;
        TriggerWatchCombo.IsEnabled = watch;
        TriggerAreaLabel.IsEnabled = !watch;
        TriggerAreaCombo.IsEnabled = !watch;
        TriggerAddressLabel.IsEnabled = !watch;
        TriggerAddressNumber.IsEnabled = !watch;
    }

    private void UpdateMatchState()
    {
        var hasExpectedValue = GetSelectedMatchOperator() is not null;
        var discrete = IsDiscreteTrigger();
        var text = IsStringTrigger();
        var floating = IsFloatingTrigger();
        MatchValueLabel.IsEnabled = hasExpectedValue;
        MatchValueNumber.Visibility = !discrete && !text ? Visibility.Visible : Visibility.Collapsed;
        MatchBitValueCombo.Visibility = discrete ? Visibility.Visible : Visibility.Collapsed;
        MatchStringValueText.Visibility = text ? Visibility.Visible : Visibility.Collapsed;
        MatchValueNumber.IsEnabled = hasExpectedValue && !discrete && !text;
        MatchBitValueCombo.IsEnabled = hasExpectedValue && discrete;
        MatchStringValueText.IsEnabled = hasExpectedValue && text;
        MatchValueLabel.Text = discrete ? "Expected state" : "Expected value";
        ConfigureNumericBox(MatchValueNumber, floating);
    }

    private void RefreshMatchOperatorItems()
    {
        if (MatchOperatorCombo is null)
        {
            return;
        }

        var previous = MatchOperatorCombo.SelectedItem?.ToString();
        var previousHadValue = GetSelectedMatchOperator() is not null;
        var items = IsNumericTrigger() ? NumericMatchOperatorItems : DiscreteMatchOperatorItems;

        MatchOperatorCombo.ItemsSource = items;
        MatchOperatorCombo.SelectedItem = items.Contains(previous)
            ? previous
            : previousHadValue
                ? MatchEquals
                : MatchAny;

        if (IsDiscreteTrigger())
        {
            MatchBitValueCombo.SelectedItem = ReadNumber(MatchValueNumber, 0, 1) == 0 ? BitOff : BitOn;
        }
        else if (MatchBitValueCombo.SelectedItem is string bitValue)
        {
            MatchValueNumber.Value = string.Equals(bitValue, BitOn, StringComparison.Ordinal) ? 1 : 0;
        }
    }

    private WriteReactionMatchOperator? GetSelectedMatchOperator()
    {
        return MatchOperatorCombo.SelectedItem is string text && MatchOperators.TryGetValue(text, out var matchOperator)
            ? matchOperator
            : null;
    }

    private bool IsTriggerWatchSource()
    {
        return string.Equals(TriggerKindCombo.SelectedItem?.ToString(), SourceWatch, StringComparison.Ordinal);
    }

    private bool IsTargetWatchSource()
    {
        return string.Equals(TargetKindCombo.SelectedItem?.ToString(), SourceWatch, StringComparison.Ordinal);
    }

    private bool IsDiscreteTrigger()
    {
        return GetTriggerDataType() == WatchDataTypes.Bool;
    }

    private bool IsStringTrigger()
    {
        return GetTriggerDataType() == WatchDataTypes.String;
    }

    private bool IsNumericTrigger()
    {
        var dataType = GetTriggerDataType();
        return dataType != WatchDataTypes.Bool && dataType != WatchDataTypes.String;
    }

    private bool IsStringTarget()
    {
        return GetTargetDataType() == WatchDataTypes.String;
    }

    private bool IsFloatingTrigger()
    {
        return GetTriggerDataType() is WatchDataTypes.Float32 or WatchDataTypes.Double;
    }

    private bool IsFloatingTarget()
    {
        return GetTargetDataType() is WatchDataTypes.Float32 or WatchDataTypes.Double;
    }

    private bool IsBoolTarget()
    {
        return GetTargetDataType() == WatchDataTypes.Bool;
    }

    private string GetTriggerDataType()
    {
        if (IsTriggerWatchSource() && TriggerWatchCombo.SelectedItem is WatchItem watch)
        {
            return WatchDataTypes.NormalizeForArea(watch.Area, watch.DataType);
        }

        return TriggerAreaCombo.SelectedItem is MemoryArea.Coils or MemoryArea.DiscreteInputs
            ? WatchDataTypes.Bool
            : WatchDataTypes.UInt16;
    }

    private string GetTargetDataType()
    {
        if (IsTargetWatchSource() && TargetWatchCombo.SelectedItem is WatchItem watch)
        {
            return WatchDataTypes.NormalizeForArea(watch.Area, watch.DataType);
        }

        return TargetAreaCombo.SelectedItem is MemoryArea.Coils or MemoryArea.DiscreteInputs
            ? WatchDataTypes.Bool
            : WatchDataTypes.UInt16;
    }

    private void SelectMatchOperator(WriteReactionMatchOperator matchOperator)
    {
        var text = FormatMatchOperator(matchOperator);
        var items = IsNumericTrigger() ? NumericMatchOperatorItems : DiscreteMatchOperatorItems;
        MatchOperatorCombo.SelectedItem = items.Contains(text) ? text : MatchEquals;
    }

    private void UpdateActionState()
    {
        var action = ActionCombo.SelectedItem is WriteReactionAction selected ? selected : WriteReactionAction.ResetTrigger;
        if (!IsActionValidForTarget(action))
        {
            ActionCombo.SelectedItem = WriteReactionAction.WriteValue;
            return;
        }

        var usesTarget = action is not WriteReactionAction.ResetTrigger;
        var usesValue = action is WriteReactionAction.WriteValue or WriteReactionAction.IncrementRegister;
        var valueLabel = action == WriteReactionAction.IncrementRegister ? "Step" : "Value";
        var targetWatch = IsTargetWatchSource();
        TargetKindLabel.IsEnabled = usesTarget;
        TargetKindCombo.IsEnabled = usesTarget;
        TargetWatchLabel.IsEnabled = usesTarget && targetWatch;
        TargetWatchCombo.IsEnabled = usesTarget && targetWatch;
        TargetAreaCombo.IsEnabled = usesTarget && !targetWatch;
        TargetAddressNumber.IsEnabled = usesTarget && !targetWatch;
        TargetAreaLabel.IsEnabled = usesTarget && !targetWatch;
        TargetAddressLabel.IsEnabled = usesTarget && !targetWatch;
        ValueLabel.Text = valueLabel;
        ValueLabel.IsEnabled = usesValue;
        ValueBitCombo.Visibility = IsBoolTarget() ? Visibility.Visible : Visibility.Collapsed;
        ValueNumber.Visibility = !IsBoolTarget() && !IsStringTarget() ? Visibility.Visible : Visibility.Collapsed;
        ValueText.Visibility = IsStringTarget() ? Visibility.Visible : Visibility.Collapsed;
        ValueBitCombo.IsEnabled = usesValue && IsBoolTarget();
        ValueNumber.IsEnabled = usesValue && !IsBoolTarget() && !IsStringTarget();
        ValueText.IsEnabled = usesValue && IsStringTarget();
        ConfigureNumericBox(ValueNumber, IsFloatingTarget());
        ActionDescriptionText.Text = action switch
        {
            WriteReactionAction.WriteValue => "Writes the configured value to the selected address or watch.",
            WriteReactionAction.ResetTrigger => "Writes a neutral value back to the trigger address or watch after the match.",
            WriteReactionAction.ToggleBit => "Toggles the target address or bool watch between OFF and ON.",
            WriteReactionAction.IncrementRegister => "Adds the configured step to the current target address or numeric watch.",
            _ => ""
        };
    }

    private void RefreshActionItems(WriteReactionAction? preferredAction)
    {
        if (ActionCombo is null)
        {
            return;
        }

        var actions = IsStringTarget()
            ? StringTargetActions
            : IsBoolTarget()
                ? BoolTargetActions
                : NumericTargetActions;
        var current = preferredAction ?? (ActionCombo.SelectedItem is WriteReactionAction selected ? selected : WriteReactionAction.WriteValue);
        ActionCombo.ItemsSource = actions;
        ActionCombo.SelectedItem = actions.Contains(current) ? current : WriteReactionAction.WriteValue;
    }

    private WatchItem? FindWatch(string name)
    {
        return _watches.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.Ordinal));
    }

    private bool ValidateRule(out string message, out Control? focusTarget)
    {
        message = "";
        focusTarget = null;

        if (TriggerKindCombo.SelectedItem is null)
        {
            message = "Choose a trigger source.";
            focusTarget = TriggerKindCombo;
            return false;
        }

        if (IsTriggerWatchSource() && TriggerWatchCombo.SelectedItem is not WatchItem)
        {
            message = _watches.Length == 0
                ? "Create at least one Watch before using a Watch as reaction trigger."
                : "Choose the Watch that should trigger this reaction.";
            focusTarget = TriggerWatchCombo;
            return false;
        }

        if (!IsTriggerWatchSource() && TriggerAreaCombo.SelectedItem is null)
        {
            message = "Choose the trigger memory area.";
            focusTarget = TriggerAreaCombo;
            return false;
        }

        if (MatchOperatorCombo.SelectedItem is null)
        {
            message = "Choose a match condition.";
            focusTarget = MatchOperatorCombo;
            return false;
        }

        if (GetSelectedMatchOperator() is not null && IsStringTrigger() && string.IsNullOrWhiteSpace(MatchStringValueText.Text))
        {
            message = "Enter the expected string value, or choose 'Any written value'.";
            focusTarget = MatchStringValueText;
            return false;
        }

        if (GetSelectedMatchOperator() is not null && IsFloatingTrigger() && !HasFiniteValue(MatchValueNumber))
        {
            message = "Enter a valid decimal value, or choose 'Any written value'.";
            focusTarget = MatchValueNumber;
            return false;
        }

        if (ActionCombo.SelectedItem is not WriteReactionAction action)
        {
            message = "Choose an effect action.";
            focusTarget = ActionCombo;
            return false;
        }

        var usesTarget = action is not WriteReactionAction.ResetTrigger;
        if (usesTarget && TargetKindCombo.SelectedItem is null)
        {
            message = "Choose an effect target source.";
            focusTarget = TargetKindCombo;
            return false;
        }

        if (usesTarget && IsTargetWatchSource() && TargetWatchCombo.SelectedItem is not WatchItem)
        {
            message = _watches.Length == 0
                ? "Create at least one Watch before using a Watch as reaction target."
                : "Choose the Watch that should be changed by this reaction.";
            focusTarget = TargetWatchCombo;
            return false;
        }

        if (usesTarget && !IsTargetWatchSource() && TargetAreaCombo.SelectedItem is null)
        {
            message = "Choose the target memory area.";
            focusTarget = TargetAreaCombo;
            return false;
        }

        if (!IsActionValidForTarget(action))
        {
            message = "The selected action is not compatible with the selected target.";
            focusTarget = ActionCombo;
            return false;
        }

        if (action == WriteReactionAction.IncrementRegister && !IsNumericTarget())
        {
            message = "Increment requires a numeric target.";
            focusTarget = IsTargetWatchSource() ? TargetWatchCombo : TargetAreaCombo;
            return false;
        }

        if (action is WriteReactionAction.WriteValue or WriteReactionAction.IncrementRegister &&
            IsFloatingTarget() &&
            !HasFiniteValue(ValueNumber))
        {
            message = "Enter a valid decimal value.";
            focusTarget = ValueNumber;
            return false;
        }

        return true;
    }

    private bool IsActionValidForTarget(WriteReactionAction action)
    {
        var dataType = GetTargetDataType();
        return dataType switch
        {
            WatchDataTypes.String => action is WriteReactionAction.WriteValue or WriteReactionAction.ResetTrigger,
            WatchDataTypes.Bool => action is not WriteReactionAction.IncrementRegister,
            _ => true
        };
    }

    private bool IsNumericTarget()
    {
        var dataType = GetTargetDataType();
        return dataType != WatchDataTypes.Bool && dataType != WatchDataTypes.String;
    }

    private static int ReadNumber(Wpf.Ui.Controls.NumberBox numberBox, int min, int max)
    {
        var value = numberBox.Value;
        if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
        {
            return min;
        }

        return Math.Clamp((int)Math.Round(value.Value, MidpointRounding.AwayFromZero), min, max);
    }

    private static double ReadDouble(Wpf.Ui.Controls.NumberBox numberBox)
    {
        var value = numberBox.Value;
        return value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value)
            ? value.Value
            : 0;
    }

    private static bool HasFiniteValue(Wpf.Ui.Controls.NumberBox numberBox)
    {
        var value = numberBox.Value;
        return value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value);
    }

    private static void ConfigureNumericBox(Wpf.Ui.Controls.NumberBox numberBox, bool floating)
    {
        if (floating)
        {
            numberBox.Minimum = -1_000_000_000_000;
            numberBox.Maximum = 1_000_000_000_000;
            numberBox.MaxDecimalPlaces = 15;
            return;
        }

        numberBox.Minimum = 0;
        numberBox.Maximum = 65535;
        numberBox.MaxDecimalPlaces = 0;
    }

    private static bool TryParseReactionNumber(string value, out int result)
    {
        var text = value.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return int.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out result);
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
    }

    private static bool TryParseReactionDouble(string value, out double result)
    {
        var text = value.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            ushort.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
        {
            result = hex;
            return true;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out result) ||
               double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out result);
    }

    private static bool ParseBitValue(string value)
    {
        if (value.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return TryParseReactionNumber(value, out var parsed) && parsed != 0;
    }

    private static bool CanParseFloatingText(string? value)
    {
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ||
               double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out _);
    }

    private static string NormalizeFloatingText(string? value)
    {
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var invariant))
        {
            return invariant.ToString(CultureInfo.InvariantCulture);
        }

        return double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var current)
            ? current.ToString(CultureInfo.InvariantCulture)
            : "0";
    }

    private static string FormatMatchOperator(WriteReactionMatchOperator matchOperator)
    {
        return matchOperator switch
        {
            WriteReactionMatchOperator.NotEquals => MatchNotEquals,
            WriteReactionMatchOperator.GreaterThan => MatchGreaterThan,
            WriteReactionMatchOperator.GreaterOrEqual => MatchGreaterOrEqual,
            WriteReactionMatchOperator.LessThan => MatchLessThan,
            WriteReactionMatchOperator.LessOrEqual => MatchLessOrEqual,
            _ => MatchEquals
        };
    }
}
