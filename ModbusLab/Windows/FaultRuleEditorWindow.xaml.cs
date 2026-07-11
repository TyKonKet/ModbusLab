using ModbusLab.Models;
using ModbusLab.Services;
using ModbusLab.Validation;
using System.Windows;
using System.Windows.Controls;

namespace ModbusLab;

public partial class FaultRuleEditorWindow
{
    private static readonly ComboOption[] FunctionOptions =
    [
        new(0, "Any function"),
        new(1, "01 Read Coils"),
        new(2, "02 Read Discrete Inputs"),
        new(3, "03 Read Holding Registers"),
        new(4, "04 Read Input Registers"),
        new(5, "05 Write Single Coil"),
        new(6, "06 Write Single Register"),
        new(15, "15 Write Multiple Coils"),
        new(16, "16 Write Multiple Registers"),
        new(22, "22 Mask Write Register"),
        new(23, "23 Read/Write Multiple Registers")
    ];

    private static readonly ComboOption[] ExceptionOptions =
    [
        new(0, "No exception"),
        new(1, "01 Illegal Function"),
        new(2, "02 Illegal Data Address"),
        new(3, "03 Illegal Data Value"),
        new(4, "04 Server Device Failure"),
        new(6, "06 Server Device Busy"),
        new(10, "10 Gateway Path Unavailable"),
        new(11, "11 Gateway Target Failed")
    ];

    public FaultRuleEditorWindow(string title, FaultRule source)
    {
        Rule = source.Clone();
        InitializeComponent();
        Title = title;
        FaultTitleBar.Title = title;
        FunctionCombo.ItemsSource = FunctionOptions;
        ExceptionCombo.ItemsSource = ExceptionOptions;
        LoadRule();
    }

    public FaultRule Rule { get; }

    private void LoadRule()
    {
        NameText.Text = Rule.Name;
        EnabledSwitch.IsChecked = Rule.Enabled;
        FunctionCombo.SelectedItem = FindOption(FunctionOptions, Rule.FunctionCode);
        StartAddressNumber.Value = Rule.StartAddress;
        EndAddressNumber.Value = Rule.EndAddress;
        DelayNumber.Value = Rule.DelayMs;
        ExceptionCombo.SelectedItem = FindOption(ExceptionOptions, Rule.ExceptionCode);
        DropConnectionSwitch.IsChecked = Rule.DropConnection;
        UpdateEffectState();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateRule(out var validationMessage, out var focusTarget))
        {
            await ModernDialog.WarningAsync(this, "Invalid rule", validationMessage);
            focusTarget?.Focus();
            return;
        }

        var start = ReadNumber(StartAddressNumber, 0, 9999);
        var end = ReadNumber(EndAddressNumber, 0, 9999);
        Rule.Name = string.IsNullOrWhiteSpace(NameText.Text) ? "Rule" : NameText.Text.Trim();
        Rule.Enabled = EnabledSwitch.IsChecked == true;
        Rule.FunctionCode = FunctionCombo.SelectedItem is ComboOption function ? function.Value : 0;
        Rule.StartAddress = Math.Min(start, end);
        Rule.EndAddress = Math.Max(start, end);
        Rule.DelayMs = ReadNumber(DelayNumber, 0, 600_000);
        Rule.ExceptionCode = ExceptionCombo.SelectedItem is ComboOption exception ? exception.Value : 0;
        Rule.DropConnection = DropConnectionSwitch.IsChecked == true;
        var domainValidation = DomainValidator.ValidateFaultRule(Rule);
        if (!domainValidation.IsValid)
        {
            var issue = domainValidation.Issues[0];
            await ModernDialog.WarningAsync(this, "Invalid rule", issue.Message);
            Control domainFocusTarget = issue.Field switch
            {
                nameof(FaultRule.FunctionCode) => FunctionCombo,
                nameof(FaultRule.StartAddress) or nameof(FaultRule.EndAddress) => StartAddressNumber,
                nameof(FaultRule.DelayMs) => DelayNumber,
                nameof(FaultRule.ExceptionCode) => ExceptionCombo,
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

    private void DropConnectionSwitch_Changed(object sender, RoutedEventArgs e)
    {
        UpdateEffectState();
    }

    private void UpdateEffectState()
    {
        if (ExceptionCombo is null)
        {
            return;
        }

        ExceptionCombo.IsEnabled = DropConnectionSwitch.IsChecked != true;
    }

    private bool ValidateRule(out string message, out Control? focusTarget)
    {
        message = "";
        focusTarget = null;

        if (FunctionCombo.SelectedItem is not ComboOption)
        {
            message = "Choose the function matched by this rule.";
            focusTarget = FunctionCombo;
            return false;
        }

        if (!HasFiniteValue(StartAddressNumber) || !HasFiniteValue(EndAddressNumber))
        {
            message = "Enter a valid address range.";
            focusTarget = StartAddressNumber;
            return false;
        }

        if (!HasFiniteValue(DelayNumber))
        {
            message = "Enter a valid delay in milliseconds.";
            focusTarget = DelayNumber;
            return false;
        }

        if (ExceptionCombo.SelectedItem is not ComboOption)
        {
            message = "Choose the exception behavior.";
            focusTarget = ExceptionCombo;
            return false;
        }

        return true;
    }

    private static ComboOption FindOption(IEnumerable<ComboOption> options, int value)
    {
        return options.FirstOrDefault(x => x.Value == value) ?? options.First();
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

    private static bool HasFiniteValue(Wpf.Ui.Controls.NumberBox numberBox)
    {
        var value = numberBox.Value;
        return value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value);
    }

    private sealed record ComboOption(int Value, string Label);
}
