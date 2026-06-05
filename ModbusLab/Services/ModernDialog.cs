using System.Windows;
using Wpf.Ui.Controls;

namespace ModbusLab.Services;

public static class ModernDialog
{
    public static async Task<bool> ConfirmAsync(Window owner, string title, string message, string primaryText = "Confirm", string secondaryText = "Cancel")
    {
        return await ShowCoreAsync(owner, title, message, primaryText, secondaryText, SymbolRegular.QuestionCircle20);
    }

    public static Task InfoAsync(Window owner, string title, string message)
    {
        return ShowAsync(owner, title, message, SymbolRegular.Info20);
    }

    public static Task WarningAsync(Window owner, string title, string message)
    {
        return ShowAsync(owner, title, message, SymbolRegular.Warning20);
    }

    public static Task ErrorAsync(Window owner, string title, string message)
    {
        return ShowAsync(owner, title, message, SymbolRegular.ErrorCircle20);
    }

    private static async Task ShowAsync(Window owner, string title, string message, SymbolRegular icon)
    {
        await ShowCoreAsync(owner, title, message, "OK", "", icon);
    }

    private static Task<bool> ShowCoreAsync(Window owner, string title, string message, string primaryText, string secondaryText, SymbolRegular icon)
    {
        var dialog = new ModernDialogWindow(title, message, primaryText, secondaryText, icon)
        {
            Owner = owner
        };
        dialog.ShowDialog();
        return Task.FromResult(dialog.Confirmed);
    }
}
