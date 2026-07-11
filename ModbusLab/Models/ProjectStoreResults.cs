using ModbusLab.Validation;

namespace ModbusLab.Models;

public enum ProjectLoadSource
{
    ActiveFile,
    Backup,
    NewProject,
    UnsupportedVersion,
    Blocked
}

public enum ProjectRecoveryState
{
    None,
    RecoveredFromBackup,
    NeedsNewProjectConfirmation,
    UnsupportedVersion,
    Blocked
}

public sealed record ProjectLoadResult(
    ProjectModel Project,
    ProjectLoadSource Source,
    ProjectRecoveryState RecoveryState,
    int? SourceFormatVersion,
    IReadOnlyList<string> AppliedMigrations,
    IReadOnlyList<ValidationIssue> Warnings,
    string? BackupPath = null,
    string? CorruptFilePath = null,
    string? ErrorMessage = null)
{
    public bool CanContinue => RecoveryState is not ProjectRecoveryState.UnsupportedVersion
        and not ProjectRecoveryState.Blocked;
}

public sealed record ProjectSaveResult(
    bool Success,
    bool Suppressed,
    string Path,
    DateTimeOffset? SavedAt = null,
    string? ErrorMessage = null);
