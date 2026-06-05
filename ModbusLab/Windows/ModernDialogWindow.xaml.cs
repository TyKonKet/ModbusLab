using System.Windows;
using Wpf.Ui.Controls;

namespace ModbusLab;

public partial class ModernDialogWindow
{
    public ModernDialogWindow(string title, string message, string primaryText, string secondaryText, SymbolRegular icon)
    {
        InitializeComponent();
        Title = title;
        DialogTitleBar.Title = title;
        DialogIcon.Symbol = icon;
        MessageText.Text = message;
        PrimaryButton.Content = primaryText;
        SecondaryButton.Content = secondaryText;
        SecondaryButton.Visibility = string.IsNullOrWhiteSpace(secondaryText) ? Visibility.Collapsed : Visibility.Visible;
    }

    public bool Confirmed { get; private set; }

    private void PrimaryButton_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = true;
        DialogResult = true;
    }

    private void SecondaryButton_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        DialogResult = false;
    }
}
