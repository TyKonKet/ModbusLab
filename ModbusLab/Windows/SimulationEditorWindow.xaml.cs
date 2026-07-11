using ModbusLab.Models;
using ModbusLab.Runtime;
using ModbusLab.Services;
using ModbusLab.Validation;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ModbusLab;

public partial class SimulationEditorWindow
{
    private static readonly SimulationMode[] NumericModes =
    [
        SimulationMode.Disabled,
        SimulationMode.Constant,
        SimulationMode.Counter,
        SimulationMode.Sine,
        SimulationMode.Random,
        SimulationMode.Toggle,
        SimulationMode.Ramp,
        SimulationMode.SquareWave,
        SimulationMode.Pulse,
        SimulationMode.Sawtooth,
        SimulationMode.Noise
    ];

    private static readonly SimulationMode[] BitModes =
    [
        SimulationMode.Disabled,
        SimulationMode.Constant,
        SimulationMode.Toggle,
        SimulationMode.SquareWave,
        SimulationMode.Pulse
    ];

    private readonly WatchItem[] _watches;

    public SimulationEditorWindow(string title, SimulationRule source, IEnumerable<WatchItem>? watches = null)
    {
        Rule = source.Clone();
        _watches = watches?.Select(x => x.Clone()).ToArray() ?? [];
        InitializeComponent();
        Title = title;
        SimulationTitleBar.Title = title;
        TargetKindCombo.ItemsSource = Enum.GetValues<SimulationTargetKind>();
        TargetWatchCombo.ItemsSource = _watches;
        AreaCombo.ItemsSource = Enum.GetValues<MemoryArea>();
        LoadRule();
    }

    public SimulationRule Rule { get; }

    private void LoadRule()
    {
        EnabledSwitch.IsChecked = Rule.Enabled;
        TargetKindCombo.SelectedItem = Rule.TargetKind;
        TargetWatchCombo.SelectedItem = FindWatch(Rule.TargetWatchName);
        AreaCombo.SelectedItem = Rule.Area;
        StartAddressNumber.Value = Rule.StartAddress;
        CountNumber.Value = Rule.Count;
        RefreshModeItems(Rule.Mode);
        ModeCombo.SelectedItem = IsModeValidForArea(Rule.Mode) ? Rule.Mode : SimulationMode.Toggle;
        PeriodNumber.Value = Rule.PeriodMs;
        MinimumNumber.Value = Rule.Minimum;
        MaximumNumber.Value = Rule.Maximum;
        StepNumber.Value = Rule.Step == 0 ? 1 : Rule.Step;
        BaseValueNumber.Value = Rule.BaseValue;
        NoiseAmplitudeNumber.Value = Rule.NoiseAmplitude;
        DutyCycleNumber.Value = Rule.DutyCyclePercent;
        PulseWidthNumber.Value = Rule.PulseWidthMs;
        InitialDelayNumber.Value = Rule.InitialDelayMs;
        DurationNumber.Value = Rule.DurationMs;
        MaxHitsNumber.Value = Rule.MaxHits;
        PhaseOffsetNumber.Value = Rule.PhaseOffsetMs;
        JitterNumber.Value = Rule.JitterMs;
        AdvancedTimingExpander.IsExpanded = HasAdvancedTiming(Rule);
        UpdateModeState();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateRule(out var validationMessage, out var focusTarget))
        {
            await ModernDialog.WarningAsync(this, "Invalid simulation rule", validationMessage);
            focusTarget?.Focus();
            return;
        }

        Rule.Enabled = EnabledSwitch.IsChecked == true;
        Rule.TargetKind = TargetKindCombo.SelectedItem is SimulationTargetKind targetKind ? targetKind : SimulationTargetKind.Address;
        Rule.TargetWatchName = (TargetWatchCombo.SelectedItem as WatchItem)?.Name ?? "";
        Rule.Area = AreaCombo.SelectedItem is MemoryArea area ? area : MemoryArea.HoldingRegisters;
        Rule.StartAddress = ReadNumber(StartAddressNumber, 0, 9999);
        Rule.Count = ReadNumber(CountNumber, 1, 10_000 - Rule.StartAddress);
        Rule.Mode = ModeCombo.SelectedItem is SimulationMode mode ? mode : SimulationMode.Disabled;
        Rule.PeriodMs = ReadNumber(PeriodNumber, 50, 600_000);
        Rule.Minimum = ReadDouble(MinimumNumber);
        Rule.Maximum = ReadDouble(MaximumNumber);
        Rule.Step = ReadDouble(StepNumber);
        Rule.BaseValue = ReadDouble(BaseValueNumber);
        Rule.NoiseAmplitude = ReadDouble(NoiseAmplitudeNumber);
        Rule.DutyCyclePercent = ReadDouble(DutyCycleNumber);
        Rule.PulseWidthMs = ReadNumber(PulseWidthNumber, 0, 600_000);
        Rule.InitialDelayMs = ReadNumber(InitialDelayNumber, 0, 600_000);
        Rule.DurationMs = ReadNumber(DurationNumber, 0, 600_000);
        Rule.MaxHits = ReadLong(MaxHitsNumber, 0, 1_000_000);
        Rule.PhaseOffsetMs = ReadNumber(PhaseOffsetNumber, 0, 600_000);
        Rule.JitterMs = ReadNumber(JitterNumber, 0, 600_000);
        var domainValidation = DomainValidator.ValidateSimulationRule(Rule, _watches);
        if (!domainValidation.IsValid)
        {
            var issue = domainValidation.Issues[0];
            await ModernDialog.WarningAsync(this, "Invalid simulation rule", issue.Message);
            Control domainFocusTarget = issue.Field switch
            {
                nameof(SimulationRule.TargetWatchName) => TargetWatchCombo,
                nameof(SimulationRule.StartAddress) => StartAddressNumber,
                nameof(SimulationRule.Count) => CountNumber,
                nameof(SimulationRule.Mode) => ModeCombo,
                nameof(SimulationRule.PeriodMs) => PeriodNumber,
                nameof(SimulationRule.Minimum) => MinimumNumber,
                nameof(SimulationRule.Maximum) => MaximumNumber,
                nameof(SimulationRule.Step) => StepNumber,
                nameof(SimulationRule.BaseValue) => BaseValueNumber,
                nameof(SimulationRule.NoiseAmplitude) => NoiseAmplitudeNumber,
                nameof(SimulationRule.DutyCyclePercent) => DutyCycleNumber,
                nameof(SimulationRule.PulseWidthMs) => PulseWidthNumber,
                nameof(SimulationRule.InitialDelayMs) => InitialDelayNumber,
                nameof(SimulationRule.DurationMs) => DurationNumber,
                nameof(SimulationRule.MaxHits) => MaxHitsNumber,
                nameof(SimulationRule.PhaseOffsetMs) => PhaseOffsetNumber,
                nameof(SimulationRule.JitterMs) => JitterNumber,
                _ => ModeCombo
            };
            domainFocusTarget.Focus();
            return;
        }

        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void AreaCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshModeItems(ModeCombo.SelectedItem is SimulationMode mode ? mode : Rule.Mode);
        UpdateModeState();
    }

    private void TargetKindCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshModeItems(ModeCombo.SelectedItem is SimulationMode mode ? mode : Rule.Mode);
        UpdateModeState();
    }

    private void TargetWatchCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshModeItems(ModeCombo.SelectedItem is SimulationMode mode ? mode : Rule.Mode);
        UpdateModeState();
    }

    private void ModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateModeState();
    }

    private void RefreshModeItems(SimulationMode preferredMode)
    {
        if (ModeCombo is null)
        {
            return;
        }

        var modes = IsBitArea() ? BitModes : NumericModes;
        ModeCombo.ItemsSource = modes;
        ModeCombo.SelectedItem = modes.Contains(preferredMode) ? preferredMode : modes[0];
    }

    private void UpdateModeState()
    {
        if (ModeCombo is null)
        {
            return;
        }

        var mode = ModeCombo.SelectedItem is SimulationMode selected ? selected : SimulationMode.Disabled;
        var targetWatch = IsWatchTarget();
        SetTargetFieldVisibility(targetWatch);

        var usesPeriod = mode is not SimulationMode.Disabled and not SimulationMode.Constant;
        var usesBounds = !IsBitArea() && mode is SimulationMode.Counter or SimulationMode.Sine or SimulationMode.Random or SimulationMode.Ramp or SimulationMode.SquareWave or SimulationMode.Pulse or SimulationMode.Sawtooth;
        var usesConstantValue = !IsBitArea() && mode == SimulationMode.Constant;
        var usesStep = !IsBitArea() && mode is SimulationMode.Counter or SimulationMode.Ramp;
        var usesBaseValue = !IsBitArea() && mode == SimulationMode.Noise;
        var usesNoise = !IsBitArea() && mode == SimulationMode.Noise;
        var usesDuty = mode == SimulationMode.SquareWave;
        var usesPulse = mode == SimulationMode.Pulse;
        PeriodRow.Visibility = usesPeriod ? Visibility.Visible : Visibility.Collapsed;
        MinimumRow.Visibility = usesBounds || usesConstantValue ? Visibility.Visible : Visibility.Collapsed;
        MaximumRow.Visibility = usesBounds ? Visibility.Visible : Visibility.Collapsed;
        StepRow.Visibility = usesStep ? Visibility.Visible : Visibility.Collapsed;
        BaseValueRow.Visibility = usesBaseValue ? Visibility.Visible : Visibility.Collapsed;
        NoiseAmplitudeRow.Visibility = usesNoise ? Visibility.Visible : Visibility.Collapsed;
        DutyCycleRow.Visibility = usesDuty ? Visibility.Visible : Visibility.Collapsed;
        PulseWidthRow.Visibility = usesPulse ? Visibility.Visible : Visibility.Collapsed;
        MinimumLabel.Text = usesConstantValue ? "Value" : "Minimum";
        ModeDescriptionText.Text = mode switch
        {
            SimulationMode.Disabled => "The rule is saved but does not write values.",
            SimulationMode.Constant => "Writes a stable value.",
            SimulationMode.Counter => "Writes an increasing value, wrapping to the minimum when it reaches the maximum.",
            SimulationMode.Sine => "Writes a smooth oscillating value between minimum and maximum.",
            SimulationMode.Random => "Writes a random value between minimum and maximum on every period.",
            SimulationMode.Toggle => IsBitArea()
                ? "Switches the selected bits between OFF and ON."
                : "Alternates the selected registers between 0 and 1.",
            SimulationMode.Ramp => "Moves linearly between minimum and maximum, then reverses.",
            SimulationMode.SquareWave => "Alternates between minimum and maximum using the duty cycle.",
            SimulationMode.Pulse => "Writes the maximum briefly, then returns to the minimum.",
            SimulationMode.Sawtooth => "Rises from minimum to maximum, then jumps back to minimum.",
            SimulationMode.Noise => "Writes the base value with random noise added.",
            _ => ""
        };
        RefreshPreview();
    }

    private bool ValidateRule(out string message, out Control? focusTarget)
    {
        message = "";
        focusTarget = null;

        if (AreaCombo.SelectedItem is not MemoryArea)
        {
            message = "Choose the memory area to simulate.";
            focusTarget = AreaCombo;
            return false;
        }

        if (ModeCombo.SelectedItem is not SimulationMode mode)
        {
            message = "Choose the simulation mode.";
            focusTarget = ModeCombo;
            return false;
        }

        if (IsWatchTarget() && TargetWatchCombo.SelectedItem is not WatchItem)
        {
            message = _watches.Length == 0
                ? "Create at least one Watch before using a Watch simulation target."
                : "Choose the Watch that should be simulated.";
            focusTarget = TargetWatchCombo;
            return false;
        }

        if (!IsModeValidForArea(mode))
        {
            message = "The selected mode is not compatible with the selected memory area.";
            focusTarget = ModeCombo;
            return false;
        }

        if (!IsWatchTarget())
        {
            var start = ReadNumber(StartAddressNumber, 0, 9999);
            var count = ReadNumber(CountNumber, 1, 10_000);
            if (start + count > 10_000)
            {
                message = "The selected range exceeds the available 0..9999 address space.";
                focusTarget = CountNumber;
                return false;
            }
        }

        if (mode != SimulationMode.Disabled && !HasFiniteValue(PeriodNumber))
        {
            message = "Enter a valid period in milliseconds.";
            focusTarget = PeriodNumber;
            return false;
        }

        if (!IsBitArea() && mode is SimulationMode.Constant or SimulationMode.Counter or SimulationMode.Sine or SimulationMode.Random or SimulationMode.Ramp or SimulationMode.SquareWave or SimulationMode.Pulse or SimulationMode.Sawtooth)
        {
            if (!HasFiniteValue(MinimumNumber) || !HasFiniteValue(MaximumNumber))
            {
                message = "Enter valid minimum and maximum values.";
                focusTarget = MinimumNumber;
                return false;
            }

            if (ReadDouble(MinimumNumber) > ReadDouble(MaximumNumber))
            {
                message = "Minimum must be less than or equal to maximum.";
                focusTarget = MinimumNumber;
                return false;
            }
        }

        if (mode == SimulationMode.Counter && (!HasFiniteValue(StepNumber) || ReadDouble(StepNumber) <= 0))
        {
            message = "Counter step must be greater than zero.";
            focusTarget = StepNumber;
            return false;
        }

        if (mode == SimulationMode.Ramp && (!HasFiniteValue(StepNumber) || ReadDouble(StepNumber) <= 0))
        {
            message = "Ramp step must be greater than zero.";
            focusTarget = StepNumber;
            return false;
        }

        if (mode == SimulationMode.Noise && (!HasFiniteValue(NoiseAmplitudeNumber) || ReadDouble(NoiseAmplitudeNumber) < 0))
        {
            message = "Noise amplitude must be zero or greater.";
            focusTarget = NoiseAmplitudeNumber;
            return false;
        }

        if (mode == SimulationMode.SquareWave && (!HasFiniteValue(DutyCycleNumber) || ReadDouble(DutyCycleNumber) is < 0 or > 100))
        {
            message = "Duty cycle must be between 0 and 100.";
            focusTarget = DutyCycleNumber;
            return false;
        }

        return true;
    }

    private bool IsModeValidForArea(SimulationMode mode)
    {
        return IsBitArea() ? BitModes.Contains(mode) : NumericModes.Contains(mode);
    }

    private bool IsBitArea()
    {
        if (IsWatchTarget() && TargetWatchCombo.SelectedItem is WatchItem watch)
        {
            return watch.DataType == WatchDataTypes.Bool || watch.Area is MemoryArea.Coils or MemoryArea.DiscreteInputs;
        }

        return AreaCombo.SelectedItem is MemoryArea.Coils or MemoryArea.DiscreteInputs;
    }

    private bool IsWatchTarget()
    {
        return TargetKindCombo.SelectedItem is SimulationTargetKind.Watch;
    }

    private WatchItem? FindWatch(string name)
    {
        return _watches.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.Ordinal));
    }

    private void SetTargetFieldVisibility(bool watchTarget)
    {
        var watchVisibility = watchTarget ? Visibility.Visible : Visibility.Collapsed;
        var addressVisibility = watchTarget ? Visibility.Collapsed : Visibility.Visible;

        TargetWatchLabel.Visibility = watchVisibility;
        TargetWatchCombo.Visibility = watchVisibility;
        TargetWatchRow.Visibility = watchVisibility;
        AreaLabel.Visibility = addressVisibility;
        AreaCombo.Visibility = addressVisibility;
        AddressAreaRow.Visibility = addressVisibility;
        StartAddressLabel.Visibility = addressVisibility;
        StartAddressNumber.Visibility = addressVisibility;
        StartAddressRow.Visibility = addressVisibility;
        CountLabel.Visibility = addressVisibility;
        CountNumber.Visibility = addressVisibility;
        CountRow.Visibility = addressVisibility;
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

    private static long ReadLong(Wpf.Ui.Controls.NumberBox numberBox, long min, long max)
    {
        var value = numberBox.Value;
        if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
        {
            return min;
        }

        return Math.Clamp((long)Math.Round(value.Value, MidpointRounding.AwayFromZero), min, max);
    }

    private void PreviewCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        RefreshPreview();
    }

    private void PreviewValue_Changed(object sender, Wpf.Ui.Controls.NumberBoxValueChangedEventArgs e)
    {
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        if (PreviewCanvas is null || PreviewLine is null || ModeCombo?.SelectedItem is not SimulationMode mode || mode == SimulationMode.Disabled)
        {
            if (PreviewLine is not null)
            {
                PreviewLine.Points = new PointCollection();
            }

            if (PreviewEmptyText is not null)
            {
                PreviewEmptyText.Visibility = Visibility.Visible;
            }

            return;
        }

        var width = Math.Max(1, PreviewCanvas.ActualWidth);
        var height = Math.Max(1, PreviewCanvas.ActualHeight);
        var sampleRule = CreatePreviewRule(mode);
        var points = new PointCollection();
        var samples = Math.Max(24, (int)Math.Min(100, width / 4));
        var min = Math.Min(sampleRule.Minimum, sampleRule.Maximum);
        var max = Math.Max(sampleRule.Minimum, sampleRule.Maximum);
        if (sampleRule.Mode == SimulationMode.Noise)
        {
            min = sampleRule.BaseValue - Math.Abs(sampleRule.NoiseAmplitude);
            max = sampleRule.BaseValue + Math.Abs(sampleRule.NoiseAmplitude);
        }

        if (Math.Abs(max - min) < 0.000001)
        {
            max = min + 1;
        }

        for (var i = 0; i < samples; i++)
        {
            var elapsed = (long)(i / (double)(samples - 1) * Math.Max(sampleRule.PeriodMs * 3, 1000));
            var value = SimulationSignalEvaluator.Evaluate(sampleRule, elapsed, i, 0);
            var x = i / (double)(samples - 1) * width;
            var y = height - Math.Clamp((value - min) / (max - min), 0, 1) * height;
            points.Add(new Point(x, y));
        }

        PreviewLine.Points = points;
        PreviewEmptyText.Visibility = points.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private SimulationRule CreatePreviewRule(SimulationMode mode)
    {
        return new SimulationRule
        {
            Mode = mode,
            PeriodMs = ReadNumber(PeriodNumber, 50, 600_000),
            Minimum = HasFiniteValue(MinimumNumber) ? ReadDouble(MinimumNumber) : 0,
            Maximum = HasFiniteValue(MaximumNumber) ? ReadDouble(MaximumNumber) : 100,
            Step = HasFiniteValue(StepNumber) ? ReadDouble(StepNumber) : 1,
            BaseValue = HasFiniteValue(BaseValueNumber) ? ReadDouble(BaseValueNumber) : 0,
            NoiseAmplitude = HasFiniteValue(NoiseAmplitudeNumber) ? ReadDouble(NoiseAmplitudeNumber) : 1,
            DutyCyclePercent = HasFiniteValue(DutyCycleNumber) ? ReadDouble(DutyCycleNumber) : 50,
            PulseWidthMs = ReadNumber(PulseWidthNumber, 0, 600_000),
            PhaseOffsetMs = ReadNumber(PhaseOffsetNumber, 0, 600_000)
        };
    }

    private static bool HasAdvancedTiming(SimulationRule rule)
    {
        return rule.InitialDelayMs > 0 ||
               rule.DurationMs > 0 ||
               rule.MaxHits > 0 ||
               rule.PhaseOffsetMs > 0 ||
               rule.JitterMs > 0;
    }
}
