using ModbusLab.Services;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;

namespace ModbusLab;

internal enum UpdateDialogAction
{
    Dismiss,
    ViewRelease,
    SkipVersion,
    DisableChecks
}

public partial class UpdateAvailableWindow
{
    private readonly UpdateReleaseInfo _release;

    internal UpdateAvailableWindow(UpdateReleaseInfo release)
    {
        _release = release;
        InitializeComponent();
        ReleaseNameText.Text = release.ReleaseName;
        ReleaseNameText.ToolTip = release.ReleaseName;
        InstalledVersionText.Text = release.InstalledVersionDisplay;
        LatestVersionText.Text = release.ReleaseVersionDisplay;
        PublishedText.Text = release.PublishedAt?.ToLocalTime().ToString("D", CultureInfo.CurrentCulture) ?? "Unknown";
    }

    internal UpdateDialogAction Action { get; private set; } = UpdateDialogAction.Dismiss;

    private async void ViewRelease_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(_release.ReleaseUri.AbsoluteUri)
            {
                UseShellExecute = true
            });
            Action = UpdateDialogAction.ViewRelease;
            DialogResult = true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            await ModernDialog.ErrorAsync(this, "Cannot open release", ex.Message);
        }
    }

    private void SkipVersion_Click(object sender, RoutedEventArgs e)
    {
        Action = UpdateDialogAction.SkipVersion;
        DialogResult = true;
    }

    private void DisableChecks_Click(object sender, RoutedEventArgs e)
    {
        Action = UpdateDialogAction.DisableChecks;
        DialogResult = true;
    }
}
