using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModbusLab.Validation;

namespace ModbusLab.Models;

public static class ProjectStore
{
    public const int CurrentFormatVersion = 2;

    private const int MaxBackupCount = 30;
    private static string? _configuredPath;

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static bool SuppressSave { get; set; }

    public static void ConfigurePath(string? path)
    {
        _configuredPath = string.IsNullOrWhiteSpace(path)
            ? null
            : Path.GetFullPath(path);
    }

    public static string DefaultPath
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModbusLab");
            return Path.Combine(dir, "ModbusLab.modbuslab.json");
        }
    }

    public static string CurrentPath => _configuredPath ?? DefaultPath;

    public static ProjectLoadResult Load() => Load(PreserveCorruptProject);

    internal static ProjectLoadResult Load(Func<string> corruptFilePreserver)
    {
        ArgumentNullException.ThrowIfNull(corruptFilePreserver);
        if (!File.Exists(CurrentPath))
        {
            var defaultModel = ProjectModel.CreateDefault();
            defaultModel.IsFirstRun = true;
            return CreateLoadResult(defaultModel, ProjectLoadSource.NewProject, ProjectRecoveryState.None,
                CurrentFormatVersion, []);
        }

        try
        {
            var loaded = LoadProjectFile(CurrentPath);
            return CreateLoadResult(loaded.Model, ProjectLoadSource.ActiveFile, ProjectRecoveryState.None,
                loaded.SourceFormatVersion, loaded.AppliedMigrations);
        }
        catch (UnsupportedProjectVersionException ex)
        {
            return new ProjectLoadResult(
                ProjectModel.CreateDefault(),
                ProjectLoadSource.UnsupportedVersion,
                ProjectRecoveryState.UnsupportedVersion,
                ex.FormatVersion,
                [],
                [],
                ErrorMessage: ex.Message);
        }
        catch (Exception ex) when (IsCorruptProjectException(ex))
        {
            return RecoverCorruptProject(ex, corruptFilePreserver);
        }
        catch (Exception ex)
        {
            return CreateBlockedResult($"The project could not be read: {ex.Message}");
        }
    }

    public static void NormalizeProject(ProjectModel model)
    {
        model.FormatVersion = CurrentFormatVersion;
        model.Servers ??= [];
        model.SkippedUpdateVersion = string.IsNullOrWhiteSpace(model.SkippedUpdateVersion)
            ? null
            : model.SkippedUpdateVersion.Trim();
        model.Mcp ??= new McpSettings();
        model.UiState ??= new UiState();
        if (string.IsNullOrWhiteSpace(model.Mcp.AccessToken))
        {
            model.Mcp.AccessToken = McpSettings.GenerateAccessToken();
        }
    }

    public static void NormalizeServer(ServerProfile server)
    {
        server.SimulationRules ??= [];
        server.FaultRules ??= [];
        server.WriteReactionRules ??= [];
        server.WatchItems ??= [];
        server.Memory ??= MemoryImage.CreateDefault();
        server.Memory.EnsureDefaultSizes();
        server.StartupSnapshot?.EnsureDefaultSizes();
    }

    public static ProjectSaveResult Save(ProjectModel model, bool createBackup = true)
    {
        if (SuppressSave)
        {
            return new ProjectSaveResult(true, true, CurrentPath);
        }

        var temporaryPath = string.Empty;
        try
        {
            var directory = Path.GetDirectoryName(CurrentPath)
                ?? throw new InvalidOperationException("The project path has no parent directory.");
            Directory.CreateDirectory(directory);

            model.FormatVersion = CurrentFormatVersion;
            var json = JsonSerializer.Serialize(model, JsonOptions);
            temporaryPath = Path.Combine(directory, $".{Path.GetFileName(CurrentPath)}.{Guid.NewGuid():N}.tmp");
            WriteDurableFile(temporaryPath, json);

            // Verify the exact bytes that will replace the active file before touching it.
            var verified = LoadProjectFile(temporaryPath);
            if (verified.SourceFormatVersion != CurrentFormatVersion)
            {
                throw new InvalidDataException("The serialized project failed format verification.");
            }

            if (createBackup)
            {
                BackupExistingConfig();
            }

            if (File.Exists(CurrentPath))
            {
                File.Replace(temporaryPath, CurrentPath, null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temporaryPath, CurrentPath);
            }

            temporaryPath = string.Empty;
            PruneBackups();
            return new ProjectSaveResult(true, false, CurrentPath, DateTimeOffset.Now);
        }
        catch (Exception ex)
        {
            return new ProjectSaveResult(false, false, CurrentPath, ErrorMessage: ex.Message);
        }
        finally
        {
            if (!string.IsNullOrEmpty(temporaryPath))
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch
                {
                    // Cleanup is best-effort; the active project was never replaced.
                }
            }
        }
    }

    private static ProjectLoadResult RecoverCorruptProject(Exception activeFileError, Func<string> corruptFilePreserver)
    {
        LoadedProject? recovered = null;
        string? backupPath = null;

        try
        {
            foreach (var candidate in EnumerateBackupsNewestFirst())
            {
                try
                {
                    recovered = LoadProjectFile(candidate.FullName);
                    backupPath = candidate.FullName;
                    break;
                }
                catch (Exception ex) when (IsCorruptProjectException(ex) ||
                                           ex is UnsupportedProjectVersionException or IOException or UnauthorizedAccessException)
                {
                    // Keep searching: a newer backup may itself be corrupt or unsupported.
                }
            }
        }
        catch (Exception ex)
        {
            return CreateBlockedResult($"Backups could not be inspected: {ex.Message}");
        }

        string corruptFilePath;
        try
        {
            corruptFilePath = corruptFilePreserver();
        }
        catch (Exception ex)
        {
            return CreateBlockedResult(
                $"The corrupt project could not be preserved, so recovery was stopped: {ex.Message}");
        }

        if (recovered is not null)
        {
            recovered.Model.IsFirstRun = false;
            var result = CreateLoadResult(
                recovered.Model,
                ProjectLoadSource.Backup,
                ProjectRecoveryState.RecoveredFromBackup,
                recovered.SourceFormatVersion,
                recovered.AppliedMigrations,
                backupPath,
                corruptFilePath,
                activeFileError.Message);
            return result;
        }

        var newProject = ProjectModel.CreateDefault();
        newProject.IsFirstRun = true;
        return CreateLoadResult(
            newProject,
            ProjectLoadSource.NewProject,
            ProjectRecoveryState.NeedsNewProjectConfirmation,
            CurrentFormatVersion,
            [],
            corruptFilePath: corruptFilePath,
            errorMessage: activeFileError.Message);
    }

    private static ProjectLoadResult CreateLoadResult(
        ProjectModel model,
        ProjectLoadSource source,
        ProjectRecoveryState recoveryState,
        int? sourceFormatVersion,
        IReadOnlyList<string> appliedMigrations,
        string? backupPath = null,
        string? corruptFilePath = null,
        string? errorMessage = null)
    {
        var warnings = DomainValidator.ValidateProject(model);
        return new ProjectLoadResult(
            model,
            source,
            recoveryState,
            sourceFormatVersion,
            appliedMigrations,
            warnings,
            backupPath,
            corruptFilePath,
            errorMessage);
    }

    private static ProjectLoadResult CreateBlockedResult(string errorMessage)
    {
        return new ProjectLoadResult(
            ProjectModel.CreateDefault(),
            ProjectLoadSource.Blocked,
            ProjectRecoveryState.Blocked,
            null,
            [],
            [],
            ErrorMessage: errorMessage);
    }

    private static LoadedProject LoadProjectFile(string path)
    {
        var json = File.ReadAllText(path);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("The project root must be a JSON object.");
        }

        var sourceFormatVersion = 1;
        if (document.RootElement.TryGetProperty(nameof(ProjectModel.FormatVersion), out var formatElement))
        {
            if (formatElement.ValueKind != JsonValueKind.Number || !formatElement.TryGetInt32(out sourceFormatVersion))
            {
                throw new InvalidDataException("FormatVersion must be an integer.");
            }
        }

        if (sourceFormatVersion > CurrentFormatVersion)
        {
            throw new UnsupportedProjectVersionException(sourceFormatVersion);
        }

        if (sourceFormatVersion < 1)
        {
            throw new InvalidDataException($"FormatVersion {sourceFormatVersion} is invalid.");
        }

        var model = JsonSerializer.Deserialize<ProjectModel>(json, JsonOptions)
            ?? throw new InvalidDataException("The project did not contain a model.");
        var migrations = new List<string>();

        if (sourceFormatVersion == 1)
        {
            MigrateV1ToV2(model);
            migrations.Add("v1 -> v2");
        }

        NormalizeProject(model);
        if (model.Servers.Count == 0)
        {
            model.Servers.Add(ServerProfile.CreateDefault("Server 1", "0.0.0.0", 502));
        }

        foreach (var server in model.Servers)
        {
            NormalizeServer(server);
        }

        return new LoadedProject(model, sourceFormatVersion, migrations);
    }

    private static void MigrateV1ToV2(ProjectModel model)
    {
        // v2 makes the format version explicit. Existing values are intentionally preserved.
        model.FormatVersion = CurrentFormatVersion;
    }

    private static bool IsCorruptProjectException(Exception exception)
    {
        return exception is JsonException or InvalidDataException or NotSupportedException;
    }

    private static IEnumerable<FileInfo> EnumerateBackupsNewestFirst()
    {
        var backupDirectory = Path.Combine(Path.GetDirectoryName(CurrentPath)!, "Backups");
        if (!Directory.Exists(backupDirectory))
        {
            return [];
        }

        return Directory.GetFiles(backupDirectory, "*.modbuslab.json")
            .Select(path => new FileInfo(path))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .ToArray();
    }

    private static string PreserveCorruptProject()
    {
        var directory = Path.GetDirectoryName(CurrentPath)!;
        var fileName = Path.GetFileName(CurrentPath);
        var stem = fileName.EndsWith(".modbuslab.json", StringComparison.OrdinalIgnoreCase)
            ? fileName[..^".modbuslab.json".Length]
            : Path.GetFileNameWithoutExtension(fileName);
        var timestamp = DateTime.UtcNow.ToString("yyyyMMdd.HHmmss.fff");
        var destination = Path.Combine(directory, $"{stem}.corrupt.{timestamp}.modbuslab.json");
        var suffix = 0;
        while (File.Exists(destination))
        {
            suffix++;
            destination = Path.Combine(directory, $"{stem}.corrupt.{timestamp}.{suffix}.modbuslab.json");
        }

        File.Copy(CurrentPath, destination, overwrite: false);
        return destination;
    }

    private static void WriteDurableFile(string path, string content)
    {
        using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = FileOptions.WriteThrough
        });
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            bufferSize: 4096, leaveOpen: true);
        writer.Write(content);
        writer.Flush();
        stream.Flush(flushToDisk: true);
    }

    private static void BackupExistingConfig()
    {
        if (!File.Exists(CurrentPath))
        {
            return;
        }

        var backupDirectory = Path.Combine(Path.GetDirectoryName(CurrentPath)!, "Backups");
        Directory.CreateDirectory(backupDirectory);
        var timestamp = DateTime.UtcNow.ToString("yyyyMMdd.HHmmss.fff");
        var backupPath = Path.Combine(backupDirectory, $"ModbusLab.{timestamp}.modbuslab.json");
        var suffix = 0;
        while (File.Exists(backupPath))
        {
            suffix++;
            backupPath = Path.Combine(backupDirectory, $"ModbusLab.{timestamp}.{suffix}.modbuslab.json");
        }

        File.Copy(CurrentPath, backupPath, overwrite: false);
    }

    private static void PruneBackups()
    {
        try
        {
            var backupDirectory = Path.Combine(Path.GetDirectoryName(CurrentPath)!, "Backups");
            if (!Directory.Exists(backupDirectory))
            {
                return;
            }

            foreach (var file in Directory.GetFiles(backupDirectory, "*.modbuslab.json")
                         .Select(path => new FileInfo(path))
                         .OrderByDescending(file => file.LastWriteTimeUtc)
                         .Skip(MaxBackupCount))
            {
                file.Delete();
            }
        }
        catch
        {
            // Cleanup is best-effort and never changes the success of an atomic save.
        }
    }

    private sealed record LoadedProject(
        ProjectModel Model,
        int SourceFormatVersion,
        IReadOnlyList<string> AppliedMigrations);

    private sealed class UnsupportedProjectVersionException(int formatVersion) : Exception(
        $"Project format version {formatVersion} is newer than the supported version {CurrentFormatVersion}.")
    {
        public int FormatVersion { get; } = formatVersion;
    }
}
