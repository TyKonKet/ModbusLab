using ModbusLab.Models;
using ModbusLab.Services;
using ModbusLab.ViewModels;
using ModbusLab.Validation;
using Microsoft.Win32;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace ModbusLab;

public partial class MainWindow
{
    private void RegisterSettingsChangeTracking()
    {
        NameText.TextChanged += SettingsInput_Changed;
        BindText.TextChanged += SettingsInput_Changed;
        UnitIdText.TextChanged += SettingsInput_Changed;
        ByteOrderCombo.SelectionChanged += SettingsInput_Changed;
        WordOrderCombo.SelectionChanged += SettingsInput_Changed;
        WriteModeCombo.SelectionChanged += SettingsInput_Changed;
        StartupMemoryCombo.SelectionChanged += SettingsInput_Changed;
        PortNumber.ValueChanged += SettingsNumber_Changed;
        DelayNumber.ValueChanged += SettingsNumber_Changed;
        MaxRpsNumber.ValueChanged += SettingsNumber_Changed;
    }

    private void SettingsInput_Changed(object sender, RoutedEventArgs e) => UpdateSettingsPendingBadge();

    private void SettingsNumber_Changed(object sender, Wpf.Ui.Controls.NumberBoxValueChangedEventArgs e) => UpdateSettingsPendingBadge();

    private void UpdateSettingsPendingBadge()
    {
        if (_loadingSettings || SelectedRuntime is not { } runtime)
        {
            SettingsPendingBadge.Visibility = Visibility.Collapsed;
            return;
        }

        var profile = runtime.Profile;
        var pending =
            !string.Equals(profile.Name, NormalizeRequiredText(NameText.Text, "Server"), StringComparison.Ordinal) ||
            !string.Equals(profile.BindAddress, NormalizeRequiredText(BindText.Text, "0.0.0.0"), StringComparison.Ordinal) ||
            profile.Port != ReadNumberBoxValueOrDefault(PortNumber, profile.Port) ||
            profile.UnitId != ParseNullableIntOrDefault(UnitIdText.Text, profile.UnitId) ||
            profile.ByteOrder != ParseEnumOrDefault(ByteOrderCombo.SelectedItem, profile.ByteOrder) ||
            profile.WordOrder != ParseEnumOrDefault(WordOrderCombo.SelectedItem, profile.WordOrder) ||
            profile.WriteMode != ParseEnumOrDefault(WriteModeCombo.SelectedItem, profile.WriteMode) ||
            profile.StartupMemoryMode != ParseEnumOrDefault(StartupMemoryCombo.SelectedItem, profile.StartupMemoryMode) ||
            profile.ResponseDelayMs != ReadNumberBoxValueOrDefault(DelayNumber, profile.ResponseDelayMs) ||
            profile.MaxRequestsPerSecond != ReadNumberBoxValueOrDefault(MaxRpsNumber, profile.MaxRequestsPerSecond);

        SettingsPendingBadge.Visibility = pending ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var options = AppRuntimeOptions.Current;
        WpfThemeService.Apply(options.ResolveTheme(_viewModel.Project.EffectiveThemeMode), this);

        if (!await ConfirmProjectRecoveryAsync())
        {
            Close();
            return;
        }

        _runtimeServicesStarted = true;
        _saveTimer.Start();
        await RestartMcpHostAsync();
        var updateCheckTask = BeginUpdateCheckOnStartup();

        if (options.StartSelectedServer && SelectedRuntime is { } selectedRuntime)
        {
            var error = await _viewModel.StartRuntimeAsync(selectedRuntime);
            if (!string.IsNullOrWhiteSpace(error))
            {
                await ModernDialog.ErrorAsync(this, "Start failed", error);
            }

            RefreshInstanceList();
            RefreshLiveViews();
            if (options.SelectDemoRow)
            {
                await Dispatcher.InvokeAsync(SelectDemoRowForCurrentPage, DispatcherPriority.ContextIdle);
            }
        }

        if (!options.SkipRestoreRunning)
        {
            var candidates = _viewModel.Runtimes.Values.Where(x => x.Profile.WasRunningOnShutdown).ToList();
            if (candidates.Count > 0)
            {
                var text = "Start the server instances that were running when ModbusLab was closed?\r\n\r\n" +
                           string.Join("\r\n", candidates.Select(x => $"{x.Profile.Name}  {x.Profile.Endpoint}"));
                if (!await ModernDialog.ConfirmAsync(this, "Restore running servers", text, "Start servers", "Skip"))
                {
                    foreach (var runtime in candidates)
                    {
                        runtime.Profile.WasRunningOnShutdown = false;
                    }

                    _viewModel.SaveNow();
                }
                else
                {
                    foreach (var runtime in candidates)
                    {
                        var error = await _viewModel.StartRuntimeAsync(runtime);
                        if (!string.IsNullOrWhiteSpace(error))
                        {
                            await ModernDialog.ErrorAsync(this, "Start failed", error);
                        }

                    }

                    RefreshInstanceList();
                    RefreshLiveViews();
                }
            }
        }

        await CompleteUpdateCheckOnStartupAsync(updateCheckTask);
    }

    private async Task<bool> ConfirmProjectRecoveryAsync()
    {
        if (_projectLoadResult.RecoveryState == ProjectRecoveryState.RecoveredFromBackup)
        {
            var confirmed = await ModernDialog.ConfirmAsync(
                this,
                "Project recovered from backup",
                "The active project was corrupt. ModbusLab loaded the newest valid backup and preserved the corrupt file.\r\n\r\n" +
                $"Backup: {_projectLoadResult.BackupPath}\r\n" +
                $"Preserved file: {_projectLoadResult.CorruptFilePath}\r\n\r\n" +
                "Repair the active project with the recovered data?",
                "Repair project",
                "Exit");
            if (!confirmed)
            {
                return false;
            }

            return await SaveRecoveredProjectAsync();
        }

        if (_projectLoadResult.RecoveryState == ProjectRecoveryState.NeedsNewProjectConfirmation)
        {
            var confirmed = await ModernDialog.ConfirmAsync(
                this,
                "No valid project backup",
                "The active project was corrupt and no valid backup could be loaded. The corrupt file was preserved.\r\n\r\n" +
                $"Preserved file: {_projectLoadResult.CorruptFilePath}\r\n\r\n" +
                "Create and save a new default project?",
                "Create new project",
                "Exit");
            if (!confirmed)
            {
                return false;
            }

            return await SaveRecoveredProjectAsync();
        }

        _allowProjectSaveOnClose = true;
        return true;
    }

    private async Task<bool> SaveRecoveredProjectAsync()
    {
        var saveResult = _viewModel.SaveNow(createBackup: false);
        if (!saveResult.Success || saveResult.Suppressed)
        {
            await ModernDialog.ErrorAsync(
                this,
                "Recovery could not be completed",
                "The active project was not replaced.\r\n\r\n" +
                (saveResult.Suppressed ? "Saving is disabled for this run." : saveResult.ErrorMessage));
            return false;
        }

        _allowProjectSaveOnClose = true;
        return true;
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _saveTimer.Stop();
        _uiTimer.Stop();
        CancelUpdateCheck();
        if (_allowProjectSaveOnClose)
        {
            SaveUiState(save: false);
        }

        WpfThemeService.Unwatch(this);
        if (_runtimeServicesStarted)
        {
            _mcpHost.StopForShutdown();
        }

        foreach (var runtime in _viewModel.Runtimes.Values)
        {
            if (_allowProjectSaveOnClose)
            {
                runtime.Profile.WasRunningOnShutdown = runtime.Server.IsRunning;
            }

            runtime.Server.Stop();
            runtime.Simulator.Stop();
        }

        if (_allowProjectSaveOnClose)
        {
            _viewModel.SaveNow();
        }
    }

    private void RefreshInstanceList()
    {
        var selectedId = SelectedRuntime?.Profile.Id;
        _viewModel.RefreshInstanceList(selectedId);
        InstancesList.SelectedItem = selectedId.HasValue
            ? _viewModel.Instances.FirstOrDefault(x => x.Runtime.Profile.Id == selectedId.Value)
            : null;
    }

    private void InstancesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ClearLiveUpdateFreezes();
        _viewModel.SelectedRuntime = (InstancesList.SelectedItem as ServerInstanceViewModel)?.Runtime;
        LoadSelectedSettings();
        RefreshMemoryGrid();
        RefreshLiveViews();
    }

    private void LoadSelectedSettings()
    {
        _loadingSettings = true;
        try
        {
            if (SelectedRuntime is not { } runtime)
            {
                return;
            }

            var profile = runtime.Profile;
            NameText.Text = profile.Name;
            BindText.Text = profile.BindAddress;
            PortNumber.Value = profile.Port;
            UnitIdText.Text = profile.UnitId?.ToString(CultureInfo.InvariantCulture) ?? "";
            ByteOrderCombo.SelectedItem = profile.ByteOrder.ToString();
            WordOrderCombo.SelectedItem = profile.WordOrder.ToString();
            WriteModeCombo.SelectedItem = profile.WriteMode.ToString();
            StartupMemoryCombo.SelectedItem = profile.StartupMemoryMode.ToString();
            ReactionTriggerScopeCombo.SelectedItem = FormatReactionTriggerScope(profile.ReactionTriggerScope);
            DelayNumber.Value = profile.ResponseDelayMs;
            MaxRpsNumber.Value = profile.MaxRequestsPerSecond;
            SettingsEditor.IsEnabled = !runtime.Server.IsRunning;
        }
        finally
        {
            _loadingSettings = false;
            UpdateSettingsPendingBadge();
        }
    }

    private async void ApplySettings_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime || _loadingSettings)
        {
            return;
        }

        if (runtime.Server.IsRunning)
        {
            await ModernDialog.InfoAsync(this, "Server running", "Stop this server before changing endpoint/settings.");
            LoadSelectedSettings();
            return;
        }

        try
        {
            var profile = runtime.Profile;
            var candidate = new ServerProfile
            {
                Name = string.IsNullOrWhiteSpace(NameText.Text) ? "Server" : NameText.Text.Trim(),
                BindAddress = string.IsNullOrWhiteSpace(BindText.Text) ? "0.0.0.0" : BindText.Text.Trim(),
                Port = ReadNumberBoxValue(PortNumber, 1, 65535, "Port"),
                UnitId = string.IsNullOrWhiteSpace(UnitIdText.Text) ? null : ParseInt(UnitIdText.Text, 0, 255, "Unit ID"),
                ByteOrder = Enum.Parse<ByteOrderMode>(ByteOrderCombo.SelectedItem?.ToString() ?? ByteOrderMode.BigEndian.ToString()),
                WordOrder = Enum.Parse<WordOrderMode>(WordOrderCombo.SelectedItem?.ToString() ?? WordOrderMode.HighWordFirst.ToString()),
                WriteMode = Enum.Parse<ModbusWriteMode>(WriteModeCombo.SelectedItem?.ToString() ?? ModbusWriteMode.Normal.ToString()),
                ReactionTriggerScope = profile.ReactionTriggerScope,
                StartupMemoryMode = Enum.Parse<StartupMemoryMode>(StartupMemoryCombo.SelectedItem?.ToString() ?? StartupMemoryMode.KeepLastState.ToString()),
                StartupSnapshot = profile.StartupSnapshot,
                ResponseDelayMs = ReadNumberBoxValue(DelayNumber, 0, 60_000, "Global delay ms"),
                MaxRequestsPerSecond = ReadNumberBoxValue(MaxRpsNumber, 0, 100_000, "Max RPS"),
                LogCapacity = profile.LogCapacity,
                AddressBase = profile.AddressBase,
                ShowClassicAddresses = profile.ShowClassicAddresses
            };
            var validation = DomainValidator.ValidateServerSettings(candidate);
            if (!validation.IsValid)
            {
                var issue = validation.Issues[0];
                Control focusTarget = issue.Field switch
                {
                    nameof(ServerProfile.Name) => NameText,
                    nameof(ServerProfile.BindAddress) => BindText,
                    nameof(ServerProfile.Port) => PortNumber,
                    nameof(ServerProfile.UnitId) => UnitIdText,
                    nameof(ServerProfile.ByteOrder) => ByteOrderCombo,
                    nameof(ServerProfile.WordOrder) => WordOrderCombo,
                    nameof(ServerProfile.WriteMode) => WriteModeCombo,
                    nameof(ServerProfile.StartupMemoryMode) or nameof(ServerProfile.StartupSnapshot) => StartupMemoryCombo,
                    nameof(ServerProfile.ResponseDelayMs) => DelayNumber,
                    nameof(ServerProfile.MaxRequestsPerSecond) => MaxRpsNumber,
                    _ => NameText
                };
                await ModernDialog.WarningAsync(this, "Invalid settings", issue.Message);
                focusTarget.Focus();
                return;
            }

            profile.Name = candidate.Name;
            profile.BindAddress = candidate.BindAddress;
            profile.Port = candidate.Port;
            profile.UnitId = candidate.UnitId;
            profile.ByteOrder = candidate.ByteOrder;
            profile.WordOrder = candidate.WordOrder;
            profile.WriteMode = candidate.WriteMode;
            profile.StartupMemoryMode = candidate.StartupMemoryMode;
            profile.ResponseDelayMs = candidate.ResponseDelayMs;
            profile.MaxRequestsPerSecond = candidate.MaxRequestsPerSecond;

            RefreshInstanceList();
            _viewModel.SaveNow();
            await Dispatcher.InvokeAsync(LoadSelectedSettings);
            UpdateSettingsPendingBadge();
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or OverflowException or ArgumentException)
        {
            await ModernDialog.WarningAsync(this, "Invalid settings", ex.Message);
        }
    }

    private void NumericTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = e.Text.Any(c => !char.IsDigit(c));
    }

    private static void NumericTextBox_OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.DataObject.GetDataPresent(DataFormats.Text))
        {
            e.CancelCommand();
            return;
        }

        var text = e.DataObject.GetData(DataFormats.Text) as string ?? "";
        if (text.Any(c => !char.IsDigit(c)))
        {
            e.CancelCommand();
        }
    }

    private async void StartSelected_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is { } runtime)
        {
            var error = await _viewModel.StartRuntimeAsync(runtime);
            if (!string.IsNullOrWhiteSpace(error))
            {
                await ModernDialog.ErrorAsync(this, "Start failed", error);
            }

            RefreshInstanceList();
            RefreshLiveViews();
        }
    }

    private void StopSelected_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is { } runtime)
        {
            _viewModel.StopRuntime(runtime);
            RefreshInstanceList();
            RefreshLiveViews();
        }
    }

    private async void StartAll_Click(object sender, RoutedEventArgs e)
    {
        var errors = await _viewModel.StartAllAsync();
        foreach (var error in errors)
        {
            await ModernDialog.ErrorAsync(this, "Start failed", error);
        }

        RefreshInstanceList();
        RefreshLiveViews();
    }

    private void StopAll_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.StopAll();
        RefreshInstanceList();
        RefreshLiveViews();
    }

    private void AddServer_Click(object sender, RoutedEventArgs e)
    {
        var runtime = _viewModel.AddServer();
        InstancesList.SelectedItem = _viewModel.Instances.FirstOrDefault(x => x.Runtime.Profile.Id == runtime.Profile.Id);
        SelectPage("Settings");
    }

    private async void CloneServer_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var clone = _viewModel.CloneSelectedServer();
            if (clone is null)
            {
                return;
            }

            InstancesList.SelectedItem = _viewModel.Instances.FirstOrDefault(x => x.Runtime.Profile.Id == clone.Profile.Id);
        }
        catch (DomainValidationException ex)
        {
            await ModernDialog.WarningAsync(this, "Cannot clone server", ex.Message);
        }
    }

    private async void ExportServer_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Export server",
            Filter = ServerProfileTransfer.FileFilter,
            DefaultExt = ServerProfileTransfer.FileExtension,
            AddExtension = true,
            FileName = ServerProfileTransfer.BuildDefaultFileName(runtime.Profile.Name)
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            ServerProfileTransfer.Export(runtime.Profile, dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            await ModernDialog.ErrorAsync(this, "Export failed", ex.Message);
        }
    }

    private async void ImportServer_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import server",
            Filter = ServerProfileTransfer.FileFilter,
            DefaultExt = ServerProfileTransfer.FileExtension,
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var profile = ServerProfileTransfer.Import(dialog.FileName);
            var runtime = _viewModel.ImportServer(profile);
            InstancesList.SelectedItem = _viewModel.Instances.FirstOrDefault(x => x.Runtime.Profile.Id == runtime.Profile.Id);
            SelectPage("Settings");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidDataException or DomainValidationException)
        {
            await ModernDialog.ErrorAsync(this, "Import failed", ex.Message);
        }
    }

    private void OpenServerSettings_Click(object sender, RoutedEventArgs e)
    {
        SelectPage("Settings");
    }

    private async void DeleteServer_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuntime is not { } runtime)
        {
            return;
        }

        if (!await ModernDialog.ConfirmAsync(this, "Delete server", $"Delete '{runtime.Profile.Name}'?", "Delete", "Cancel"))
        {
            return;
        }

        var next = _viewModel.DeleteSelectedServer();
        InstancesList.SelectedItem = next is not null
            ? _viewModel.Instances.FirstOrDefault(x => x.Runtime.Profile.Id == next.Profile.Id)
            : null;
    }
}



