using System.Text.Json;
using System.Text.Json.Nodes;
using ModbusLab.Models;
using ModbusLab.ViewModels;

namespace ModbusLab.Tests;

[Collection(ModbusTcpCollection.Name)]
public sealed class ProjectStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"ModbusLab.Tests.{Guid.NewGuid():N}");
    private readonly string _projectPath;

    public ProjectStoreTests()
    {
        Directory.CreateDirectory(_root);
        _projectPath = Path.Combine(_root, "ModbusLab.modbuslab.json");
        ProjectStore.ConfigurePath(_projectPath);
        ProjectStore.SuppressSave = false;
    }

    [Fact]
    public void MissingProjectCreatesAnUnsavedVersionTwoModel()
    {
        var result = ProjectStore.Load();

        Assert.Equal(ProjectLoadSource.NewProject, result.Source);
        Assert.Equal(ProjectRecoveryState.None, result.RecoveryState);
        Assert.Equal(ProjectStore.CurrentFormatVersion, result.Project.FormatVersion);
        Assert.True(result.Project.IsFirstRun);
        Assert.False(File.Exists(_projectPath));
    }

    [Fact]
    public void VersionOneWithoutFormatVersionIsMigratedDeterministically()
    {
        File.WriteAllText(_projectPath, """
            {
              "Servers": [],
              "ThemeMode": "Dark",
              "Mcp": { "AllowMutations": true }
            }
            """);

        var result = ProjectStore.Load();

        Assert.Equal(ProjectLoadSource.ActiveFile, result.Source);
        Assert.Equal(1, result.SourceFormatVersion);
        Assert.Equal(["v1 -> v2"], result.AppliedMigrations);
        Assert.Equal(ProjectStore.CurrentFormatVersion, result.Project.FormatVersion);
        Assert.True(result.Project.Mcp.AllowMutations);
        Assert.Single(result.Project.Servers);
    }

    [Fact]
    public void InvalidLegacyRulesAndDuplicateWatchesArePreservedAndReported()
    {
        var model = ProjectModel.CreateDefault();
        model.Servers[0].WatchItems =
        [
            new WatchItem { Name = "Duplicate", Area = MemoryArea.HoldingRegisters, Address = 1 },
            new WatchItem { Name = "duplicate", Area = MemoryArea.HoldingRegisters, Address = 2 }
        ];
        model.Servers[0].SimulationRules =
        [
            new SimulationRule
            {
                TargetKind = SimulationTargetKind.Watch,
                TargetWatchName = "Missing watch",
                Mode = SimulationMode.Counter
            }
        ];
        var root = JsonNode.Parse(JsonSerializer.Serialize(model, ProjectStore.JsonOptions))!.AsObject();
        root.Remove(nameof(ProjectModel.FormatVersion));
        File.WriteAllText(_projectPath, root.ToJsonString(ProjectStore.JsonOptions));

        var result = ProjectStore.Load();

        Assert.Equal(2, result.Project.Servers[0].WatchItems.Count);
        Assert.Equal("Duplicate", result.Project.Servers[0].WatchItems[0].Name);
        Assert.Equal("duplicate", result.Project.Servers[0].WatchItems[1].Name);
        Assert.Equal("Missing watch", result.Project.Servers[0].SimulationRules[0].TargetWatchName);
        Assert.Contains(result.Warnings, issue => issue.Message.Contains("Duplicate watch", StringComparison.Ordinal));
        Assert.Contains(result.Warnings, issue => issue.Message.Contains("was not found", StringComparison.Ordinal));
    }

    [Fact]
    public void CorruptProjectRecoversNewestValidBackupWithoutOverwritingActiveFile()
    {
        const string corruptJson = "{ this is not json";
        File.WriteAllText(_projectPath, corruptJson);
        var backupDirectory = Directory.CreateDirectory(Path.Combine(_root, "Backups"));
        var backupPath = Path.Combine(backupDirectory.FullName, "ModbusLab.valid.modbuslab.json");
        var backupModel = ProjectModel.CreateDefault();
        backupModel.Servers[0].Name = "Recovered";
        File.WriteAllText(backupPath, JsonSerializer.Serialize(backupModel, ProjectStore.JsonOptions));

        var result = ProjectStore.Load();

        Assert.Equal(ProjectLoadSource.Backup, result.Source);
        Assert.Equal(ProjectRecoveryState.RecoveredFromBackup, result.RecoveryState);
        Assert.Equal(Path.GetFullPath(backupPath), result.BackupPath);
        Assert.Equal("Recovered", result.Project.Servers[0].Name);
        Assert.NotNull(result.CorruptFilePath);
        Assert.True(File.Exists(result.CorruptFilePath));
        Assert.Equal(corruptJson, File.ReadAllText(_projectPath));

        var save = ProjectStore.Save(result.Project, createBackup: false);
        Assert.True(save.Success, save.ErrorMessage);
        Assert.Equal(ProjectLoadSource.ActiveFile, ProjectStore.Load().Source);
    }

    [Fact]
    public void RecoverySkipsCorruptNewestBackup()
    {
        File.WriteAllText(_projectPath, "not-json");
        var backupDirectory = Directory.CreateDirectory(Path.Combine(_root, "Backups"));
        var olderPath = Path.Combine(backupDirectory.FullName, "older.modbuslab.json");
        var newerPath = Path.Combine(backupDirectory.FullName, "newer.modbuslab.json");
        var olderModel = ProjectModel.CreateDefault();
        olderModel.Servers[0].Name = "Older valid";
        File.WriteAllText(olderPath, JsonSerializer.Serialize(olderModel, ProjectStore.JsonOptions));
        File.WriteAllText(newerPath, "broken");
        File.SetLastWriteTimeUtc(olderPath, DateTime.UtcNow.AddMinutes(-2));
        File.SetLastWriteTimeUtc(newerPath, DateTime.UtcNow.AddMinutes(-1));

        var result = ProjectStore.Load();

        Assert.Equal(Path.GetFullPath(olderPath), result.BackupPath);
        Assert.Equal("Older valid", result.Project.Servers[0].Name);
    }

    [Fact]
    public void CorruptProjectWithoutBackupRequiresConfirmationAndRemainsUntouched()
    {
        const string corruptJson = "[ definitely broken";
        File.WriteAllText(_projectPath, corruptJson);

        var result = ProjectStore.Load();

        Assert.Equal(ProjectLoadSource.NewProject, result.Source);
        Assert.Equal(ProjectRecoveryState.NeedsNewProjectConfirmation, result.RecoveryState);
        Assert.True(result.Project.IsFirstRun);
        Assert.NotNull(result.CorruptFilePath);
        Assert.Equal(corruptJson, File.ReadAllText(_projectPath));
        Assert.Equal(corruptJson, File.ReadAllText(result.CorruptFilePath!));
    }

    [Fact]
    public void RecoveryBlocksWhenTheCorruptOriginalCannotBePreserved()
    {
        const string corruptJson = "not-json";
        File.WriteAllText(_projectPath, corruptJson);

        var result = ProjectStore.Load(() => throw new IOException("preservation denied"));

        Assert.False(result.CanContinue);
        Assert.Equal(ProjectLoadSource.Blocked, result.Source);
        Assert.Equal(ProjectRecoveryState.Blocked, result.RecoveryState);
        Assert.Contains("preservation denied", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(corruptJson, File.ReadAllText(_projectPath));
    }

    [Fact]
    public void FutureVersionBlocksStartupWithoutRecoveryOrPreservation()
    {
        const string futureJson = "{ \"FormatVersion\": 999, \"Servers\": [] }";
        File.WriteAllText(_projectPath, futureJson);
        var backupDirectory = Directory.CreateDirectory(Path.Combine(_root, "Backups"));
        File.WriteAllText(
            Path.Combine(backupDirectory.FullName, "valid.modbuslab.json"),
            JsonSerializer.Serialize(ProjectModel.CreateDefault(), ProjectStore.JsonOptions));

        var result = ProjectStore.Load();

        Assert.False(result.CanContinue);
        Assert.Equal(ProjectLoadSource.UnsupportedVersion, result.Source);
        Assert.Equal(ProjectRecoveryState.UnsupportedVersion, result.RecoveryState);
        Assert.Equal(999, result.SourceFormatVersion);
        Assert.Equal(futureJson, File.ReadAllText(_projectPath));
        Assert.Empty(Directory.GetFiles(_root, "*.corrupt.*"));
    }

    [Fact]
    public void SaveIsAtomicVerifiedAndCreatesARecoverableBackup()
    {
        var model = ProjectModel.CreateDefault();
        model.Servers[0].Name = "Before";
        var firstSave = ProjectStore.Save(model, createBackup: false);
        Assert.True(firstSave.Success, firstSave.ErrorMessage);

        model.Servers[0].Name = "After";
        var secondSave = ProjectStore.Save(model);

        Assert.True(secondSave.Success, secondSave.ErrorMessage);
        Assert.NotNull(secondSave.SavedAt);
        Assert.Equal("After", ProjectStore.Load().Project.Servers[0].Name);
        var backup = Assert.Single(Directory.GetFiles(Path.Combine(_root, "Backups"), "*.modbuslab.json"));
        var backupJson = File.ReadAllText(backup);
        var backupModel = JsonSerializer.Deserialize<ProjectModel>(backupJson, ProjectStore.JsonOptions);
        Assert.Equal("Before", backupModel!.Servers[0].Name);
        Assert.Empty(Directory.GetFiles(_root, "*.tmp"));
    }

    [Fact]
    public void FailedSaveReturnsAnErrorAndDoesNotThrow()
    {
        var blockingFile = Path.Combine(_root, "not-a-directory");
        File.WriteAllText(blockingFile, "block");
        ProjectStore.ConfigurePath(Path.Combine(blockingFile, "ModbusLab.modbuslab.json"));

        var result = ProjectStore.Save(ProjectModel.CreateDefault());

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public void ViewModelKeepsLastSuccessfulSaveTimeWhenALaterSaveFails()
    {
        var viewModel = new MainWindowViewModel(ProjectModel.CreateDefault());
        var success = viewModel.SaveNow(createBackup: false);
        var successfulTimestamp = viewModel.LastSavedAt;
        Assert.True(success.Success, success.ErrorMessage);
        Assert.NotNull(successfulTimestamp);

        var blockingFile = Path.Combine(_root, "blocked-parent");
        File.WriteAllText(blockingFile, "block");
        ProjectStore.ConfigurePath(Path.Combine(blockingFile, "ModbusLab.modbuslab.json"));
        var failure = viewModel.SaveNow(createBackup: false);

        Assert.False(failure.Success);
        Assert.Equal(successfulTimestamp, viewModel.LastSavedAt);
        Assert.False(string.IsNullOrWhiteSpace(viewModel.LastSaveError));
    }

    [Fact]
    public void SuppressedSaveReportsSuccessWithoutClaimingAPersistedTimestamp()
    {
        ProjectStore.SuppressSave = true;

        var result = ProjectStore.Save(ProjectModel.CreateDefault());

        Assert.True(result.Success);
        Assert.True(result.Suppressed);
        Assert.Null(result.SavedAt);
        Assert.False(File.Exists(_projectPath));
    }

    public void Dispose()
    {
        ProjectStore.SuppressSave = false;
        ProjectStore.ConfigurePath(null);
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Test cleanup is best-effort on Windows when an antivirus briefly holds a file.
        }
    }
}
