using ModbusLab.Models;
using ModbusLab.Services;
using System.Windows;
using System.Windows.Controls;

namespace ModbusLab;

public partial class SimulationEditorWindow
{
    private static readonly SimulationMode[] NumericModes =
    [
        SimulationMode.Disabled,
        SimulationMode.Counter,
        SimulationMode.Sine,
        SimulationMode.Random,
        SimulationMode.Toggle
    ];

    private static readonly SimulationMode[] BitModes =
    [
        SimulationMode.Disabled,
        SimulationMode.Toggle
    ];

    public SimulationEditorWindow(string title, SimulationRule source)
    {
        Rule = source.Clone();
        InitializeComponent();
        Title = title;
        SimulationTitleBar.Title = title;
        AreaCombo.ItemsSource = Enum.GetValues<MemoryArea>();
        LoadRule();
    }

    public SimulationRule Rule { get; }

    private void LoadRule()
    {
        EnabledSwitch.IsChecked = Rule.Enabled;
        AreaCombo.SelectedItem = Rule.Area;
        StartAddressNumber.Value = Rule.StartAddress;
        CountNumber.Value = Rule.Count;
        RefreshModeItems(Rule.Mode);
        ModeCombo.SelectedItem = IsModeValidForArea(Rule.Mode) ? Rule.Mode : SimulationMode.Toggle;
        PeriodNumber.Value = Rule.PeriodMs;
        MinimumNumber.Value = Rule.Minimum;
        MaximumNumber.Value = Rule.Maximum;
        StepNumber.Value = Rule.Step == 0 ? 1 : Rule.Step;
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
        Rule.Area = AreaCombo.SelectedItem is MemoryArea area ? area : MemoryArea.HoldingRegisters;
        Rule.StartAddress = ReadNumber(StartAddressNumber, 0, 9999);
        Rule.Count = ReadNumber(CountNumber, 1, 10_000 - Rule.StartAddress);
        Rule.Mode = ModeCombo.SelectedItem is SimulationMode mode ? mode : SimulationMode.Disabled;
        Rule.PeriodMs = ReadNumber(PeriodNumber, 50, 600_000);
        Rule.Minimum = ReadDouble(MinimumNumber);
        Rule.Maximum = ReadDouble(MaximumNumber);
        Rule.Step = ReadDouble(StepNumber);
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
        var usesBounds = !IsBitArea() && mode is SimulationMode.Counter or SimulationMode.Sine or SimulationMode.Random;
        var usesStep = !IsBitArea() && mode == SimulationMode.Counter;
        MinimumLabel.IsEnabled = usesBounds;
        MinimumNumber.IsEnabled = usesBounds;
        MaximumLabel.IsEnabled = usesBounds;
        MaximumNumber.IsEnabled = usesBounds;
        StepLabel.IsEnabled = usesStep;
        StepNumber.IsEnabled = usesStep;
        PeriodNumber.IsEnabled = mode != SimulationMode.Disabled;
        ModeDescriptionText.Text = mode switch
        {
            SimulationMode.Disabled => "The rule is saved but does not write values.",
            SimulationMode.Counter => "Writes an increasing value, wrapping to the minimum when it reaches the maximum.",
            SimulationMode.Sine => "Writes a smooth oscillating value between minimum and maximum.",
            SimulationMode.Random => "Writes a random value between minimum and maximum on every period.",
            SimulationMode.Toggle => IsBitArea()
                ? "Switches the selected bits between OFF and ON."
                : "Alternates the selected registers between 0 and 1.",
            _ => ""
        };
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

        if (!IsModeValidForArea(mode))
        {
            message = "The selected mode is not compatible with the selected memory area.";
            focusTarget = ModeCombo;
            return false;
        }

        var start = ReadNumber(StartAddressNumber, 0, 9999);
        var count = ReadNumber(CountNumber, 1, 10_000);
        if (start + count > 10_000)
        {
            message = "The selected range exceeds the available 0..9999 address space.";
            focusTarget = CountNumber;
            return false;
        }

        if (mode != SimulationMode.Disabled && !HasFiniteValue(PeriodNumber))
        {
            message = "Enter a valid period in milliseconds.";
            focusTarget = PeriodNumber;
            return false;
        }

        if (!IsBitArea() && mode is SimulationMode.Counter or SimulationMode.Sine or SimulationMode.Random)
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

        return true;
    }

    private bool IsModeValidForArea(SimulationMode mode)
    {
        return IsBitArea() ? BitModes.Contains(mode) : NumericModes.Contains(mode);
    }

    private bool IsBitArea()
    {
        return AreaCombo.SelectedItem is MemoryArea.Coils or MemoryArea.DiscreteInputs;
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
}
