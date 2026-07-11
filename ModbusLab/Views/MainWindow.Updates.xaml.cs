using ModbusLab.Services;

namespace ModbusLab;

public partial class MainWindow
{
    private readonly GitHubUpdateService _githubUpdateService = new();
    private readonly CancellationTokenSource _updateCheckCancellation = new();
    private bool _updateCheckStarted;

    private Task<UpdateReleaseInfo?> BeginUpdateCheckOnStartup()
    {
        var project = _viewModel.Project;
        if (_updateCheckStarted)
        {
            return Task.FromResult<UpdateReleaseInfo?>(null);
        }

        _updateCheckStarted = true;
        return _githubUpdateService.CheckForUpdateAsync(
            project.AutomaticallyCheckForUpdates,
            AppRuntimeOptions.Current.IsAutomationRun,
            GitHubUpdateService.GetInstalledVersion(),
            project.SkippedUpdateVersion,
            _updateCheckCancellation.Token);
    }

    private async Task CompleteUpdateCheckOnStartupAsync(Task<UpdateReleaseInfo?> updateCheckTask)
    {
        var release = await updateCheckTask;
        if (release is null || _updateCheckCancellation.IsCancellationRequested || !IsLoaded)
        {
            return;
        }

        var dialog = new UpdateAvailableWindow(release)
        {
            Owner = this
        };
        dialog.ShowDialog();

        switch (dialog.Action)
        {
            case UpdateDialogAction.SkipVersion:
                _viewModel.Project.SkippedUpdateVersion = release.ReleaseVersionDisplay;
                _viewModel.SaveNow();
                break;
            case UpdateDialogAction.DisableChecks:
                _viewModel.Project.AutomaticallyCheckForUpdates = false;
                _viewModel.SaveNow();
                break;
        }
    }

    private void CancelUpdateCheck()
    {
        if (!_updateCheckCancellation.IsCancellationRequested)
        {
            _updateCheckCancellation.Cancel();
        }
    }
}
