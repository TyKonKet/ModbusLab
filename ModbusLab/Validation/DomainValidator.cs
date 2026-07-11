using ModbusLab.Models;
using ModbusLab.Runtime;
using System.Globalization;
using System.Net;

namespace ModbusLab.Validation;

public static class DomainValidator
{
    private const int MemorySize = 10_000;
    private static readonly HashSet<int> SupportedFunctions = [0, 1, 2, 3, 4, 5, 6, 15, 16, 22, 23];
    private static readonly HashSet<int> SupportedExceptions = [0, 1, 2, 3, 4, 6, 10, 11];
    private static readonly HashSet<SimulationMode> BitSimulationModes =
    [
        SimulationMode.Disabled,
        SimulationMode.Constant,
        SimulationMode.Toggle,
        SimulationMode.SquareWave,
        SimulationMode.Pulse
    ];

    public static ValidationResult<McpSettings> ValidateMcpSettings(McpSettings settings)
    {
        var issues = new List<ValidationIssue>();
        AddRangeIssue(issues, nameof(settings.Port), settings.Port, 1024, 65_535);
        if (settings.RequireToken && string.IsNullOrWhiteSpace(settings.AccessToken))
        {
            issues.Add(new(nameof(settings.AccessToken), "An access token is required while token protection is enabled."));
        }

        return new(settings, issues);
    }

    public static ValidationResult<ServerProfile> ValidateServerSettings(ServerProfile profile)
    {
        var issues = new List<ValidationIssue>();
        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            issues.Add(new(nameof(profile.Name), "Server name is required."));
        }

        if (!IPAddress.TryParse(profile.BindAddress, out _))
        {
            issues.Add(new(nameof(profile.BindAddress), "Bind address must be a valid IP address."));
        }

        AddRangeIssue(issues, nameof(profile.Port), profile.Port, 1, 65_535);
        if (profile.UnitId is { } unitId)
        {
            AddRangeIssue(issues, nameof(profile.UnitId), unitId, 0, 255);
        }

        AddRangeIssue(issues, nameof(profile.ResponseDelayMs), profile.ResponseDelayMs, 0, 60_000);
        AddRangeIssue(issues, nameof(profile.MaxRequestsPerSecond), profile.MaxRequestsPerSecond, 0, 100_000);
        AddRangeIssue(issues, nameof(profile.LogCapacity), profile.LogCapacity, 100, 500);
        AddRangeIssue(issues, nameof(profile.AddressBase), profile.AddressBase, 0, 1_000_000);
        ValidateEnum(issues, nameof(profile.ByteOrder), profile.ByteOrder);
        ValidateEnum(issues, nameof(profile.WordOrder), profile.WordOrder);
        ValidateEnum(issues, nameof(profile.WriteMode), profile.WriteMode);
        ValidateEnum(issues, nameof(profile.ReactionTriggerScope), profile.ReactionTriggerScope);
        ValidateEnum(issues, nameof(profile.StartupMemoryMode), profile.StartupMemoryMode);
        if (profile.StartupMemoryMode == StartupMemoryMode.RestoreSnapshot && profile.StartupSnapshot is null)
        {
            issues.Add(new(nameof(profile.StartupSnapshot), "RestoreSnapshot requires a captured startup snapshot."));
        }

        return new(profile, issues);
    }

    public static ValidationResult<WatchItem> ValidateWatch(
        WatchItem source,
        IEnumerable<WatchItem>? existingWatches = null,
        WatchItem? replacingWatch = null)
    {
        var watch = source.Clone();
        var issues = new List<ValidationIssue>();
        if (string.IsNullOrWhiteSpace(source.Name))
        {
            issues.Add(new(nameof(watch.Name), "Watch name is required."));
        }

        watch.Name = string.IsNullOrWhiteSpace(source.Name) ? "Watch" : source.Name.Trim();
        if (!Enum.IsDefined(source.Area))
        {
            issues.Add(new(nameof(watch.Area), "Memory area is not supported."));
        }

        var normalizedDataType = WatchDataTypes.NormalizeForArea(source.Area, source.DataType);
        if (!string.Equals(source.DataType, normalizedDataType, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new(nameof(watch.DataType), "Data type is not compatible with the selected memory area."));
        }

        watch.DataType = normalizedDataType;
        var normalizedStringFormat = WatchStringFormats.Normalize(source.StringFormat);
        if (watch.DataType == WatchDataTypes.String &&
            !string.Equals(source.StringFormat, normalizedStringFormat, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new(nameof(watch.StringFormat), "String format is not supported."));
        }

        watch.StringFormat = normalizedStringFormat;

        if (watch.Address is < 0 or >= MemorySize)
        {
            issues.Add(new(nameof(watch.Address), "Address must be between 0 and 9999."));
        }

        var requiredCount = GetWatchRangeLength(watch);
        if (WatchDataTypes.IsVariableCount(watch.DataType))
        {
            if (watch.Count is < 1 or > 125)
            {
                issues.Add(new(nameof(watch.Count), "String watch count must be between 1 and 125."));
            }

            watch.Count = Math.Clamp(watch.Count, 1, 125);
            requiredCount = watch.Count;
        }
        else
        {
            if (watch.Count != requiredCount)
            {
                issues.Add(new(nameof(watch.Count), $"{watch.DataType} requires a count of {requiredCount}."));
            }

            watch.Count = requiredCount;
        }

        if (watch.Address >= 0 && watch.Address + requiredCount > MemorySize)
        {
            issues.Add(new(nameof(watch.Count), "Watch range exceeds the available 0..9999 address space."));
        }

        if (existingWatches is not null)
        {
            var duplicate = existingWatches.Any(existing =>
                !ReferenceEquals(existing, replacingWatch) &&
                string.Equals(existing.Name, watch.Name, StringComparison.OrdinalIgnoreCase));
            if (duplicate)
            {
                issues.Add(new(nameof(watch.Name), "Watch names must be unique, ignoring case."));
            }
        }

        return new(watch, issues);
    }

    public static ValidationResult<SimulationRule> ValidateSimulationRule(
        SimulationRule source,
        IReadOnlyList<WatchItem>? watches = null)
    {
        var rule = source.Clone();
        var issues = new List<ValidationIssue>();
        WatchItem? targetWatch = null;
        if (rule.TargetKind == SimulationTargetKind.Watch)
        {
            targetWatch = ResolveUniqueWatch(watches, rule.TargetWatchName, nameof(rule.TargetWatchName), issues);
        }
        else
        {
            ValidateAddressRange(rule.StartAddress, rule.Count, nameof(rule.StartAddress), nameof(rule.Count), issues);
        }

        var bitTarget = targetWatch is not null
            ? targetWatch.Area is MemoryArea.Coils or MemoryArea.DiscreteInputs || targetWatch.DataType == WatchDataTypes.Bool
            : rule.Area is MemoryArea.Coils or MemoryArea.DiscreteInputs;
        if (bitTarget && !BitSimulationModes.Contains(rule.Mode))
        {
            issues.Add(new(nameof(rule.Mode), "The selected simulation mode is not compatible with a bit target."));
        }

        if (rule.Mode != SimulationMode.Disabled)
        {
            AddRangeIssue(issues, nameof(rule.PeriodMs), rule.PeriodMs, 50, 600_000);
        }

        ValidateFinite(rule.Minimum, nameof(rule.Minimum), issues);
        ValidateFinite(rule.Maximum, nameof(rule.Maximum), issues);
        ValidateFinite(rule.Step, nameof(rule.Step), issues);
        ValidateFinite(rule.BaseValue, nameof(rule.BaseValue), issues);
        ValidateFinite(rule.NoiseAmplitude, nameof(rule.NoiseAmplitude), issues);
        ValidateFinite(rule.DutyCyclePercent, nameof(rule.DutyCyclePercent), issues);

        if (!bitTarget && UsesBounds(rule.Mode) && rule.Minimum > rule.Maximum)
        {
            issues.Add(new(nameof(rule.Minimum), "Minimum must be less than or equal to maximum."));
        }

        if (rule.Mode is SimulationMode.Counter or SimulationMode.Ramp && rule.Step <= 0)
        {
            issues.Add(new(nameof(rule.Step), "Step must be greater than zero."));
        }

        if (rule.Mode == SimulationMode.Noise && rule.NoiseAmplitude < 0)
        {
            issues.Add(new(nameof(rule.NoiseAmplitude), "Noise amplitude must be zero or greater."));
        }

        if (rule.Mode == SimulationMode.SquareWave && rule.DutyCyclePercent is < 0 or > 100)
        {
            issues.Add(new(nameof(rule.DutyCyclePercent), "Duty cycle must be between 0 and 100."));
        }

        AddRangeIssue(issues, nameof(rule.PulseWidthMs), rule.PulseWidthMs, 0, 600_000);
        AddRangeIssue(issues, nameof(rule.InitialDelayMs), rule.InitialDelayMs, 0, 600_000);
        AddRangeIssue(issues, nameof(rule.DurationMs), rule.DurationMs, 0, 600_000);
        AddRangeIssue(issues, nameof(rule.MaxHits), rule.MaxHits, 0, 1_000_000);
        AddRangeIssue(issues, nameof(rule.PhaseOffsetMs), rule.PhaseOffsetMs, 0, 600_000);
        AddRangeIssue(issues, nameof(rule.JitterMs), rule.JitterMs, 0, 600_000);
        return new(rule, issues);
    }

    public static ValidationResult<FaultRule> ValidateFaultRule(FaultRule source)
    {
        var rule = source.Clone();
        var issues = new List<ValidationIssue>();
        rule.Name = string.IsNullOrWhiteSpace(rule.Name) ? "Rule" : rule.Name.Trim();
        if (!SupportedFunctions.Contains(rule.FunctionCode))
        {
            issues.Add(new(nameof(rule.FunctionCode), "Function code is not supported by ModbusLab."));
        }

        if (rule.StartAddress is < 0 or >= MemorySize || rule.EndAddress is < 0 or >= MemorySize || rule.StartAddress > rule.EndAddress)
        {
            issues.Add(new(nameof(rule.StartAddress), "Fault range must be ordered and contained in 0..9999."));
        }

        AddRangeIssue(issues, nameof(rule.DelayMs), rule.DelayMs, 0, 600_000);
        if (!SupportedExceptions.Contains(rule.ExceptionCode))
        {
            issues.Add(new(nameof(rule.ExceptionCode), "Exception code is not supported by ModbusLab."));
        }

        return new(rule, issues);
    }

    public static ValidationResult<WriteReactionRule> ValidateReaction(
        WriteReactionRule source,
        IReadOnlyList<WatchItem>? watches = null)
    {
        var rule = source.Clone();
        var issues = new List<ValidationIssue>();
        rule.Name = string.IsNullOrWhiteSpace(rule.Name) ? "Reaction" : rule.Name.Trim();
        var triggerType = ResolveEndpointType(
            rule.TriggerKind,
            rule.TriggerArea,
            rule.TriggerAddress,
            rule.TriggerWatchName,
            watches,
            "Trigger",
            issues,
            out _);

        if (triggerType is WatchDataTypes.Bool or WatchDataTypes.String &&
            rule.MatchOperator is not WriteReactionMatchOperator.Equals and not WriteReactionMatchOperator.NotEquals)
        {
            issues.Add(new(nameof(rule.MatchOperator), "Boolean and string triggers support only Equals and NotEquals."));
        }

        if (string.IsNullOrWhiteSpace(rule.MatchValue))
        {
            if (rule.MatchOperator != WriteReactionMatchOperator.Equals)
            {
                issues.Add(new(nameof(rule.MatchValue), "An empty match value is valid only for 'Any written value'."));
            }
        }
        else
        {
            ValidateReactionValue(triggerType, rule.MatchValue, nameof(rule.MatchValue), allowString: true, issues);
        }

        WatchItem? targetWatch = null;
        var targetType = WatchDataTypes.UInt16;
        if (rule.Action != WriteReactionAction.ResetTrigger)
        {
            targetType = ResolveEndpointType(
                rule.TargetKind,
                rule.TargetArea,
                rule.TargetAddress,
                rule.TargetWatchName,
                watches,
                "Target",
                issues,
                out targetWatch);
        }

        if (targetType == WatchDataTypes.String && rule.Action is not WriteReactionAction.WriteValue and not WriteReactionAction.ResetTrigger)
        {
            issues.Add(new(nameof(rule.Action), "String targets support only WriteValue and ResetTrigger."));
        }

        if (targetType == WatchDataTypes.Bool && rule.Action == WriteReactionAction.IncrementRegister)
        {
            issues.Add(new(nameof(rule.Action), "IncrementRegister requires a numeric target."));
        }

        if (rule.Action == WriteReactionAction.WriteValue)
        {
            if (targetWatch is not null)
            {
                issues.AddRange(ValidateWatchValue(targetWatch, rule.Value, ByteOrderMode.BigEndian, WordOrderMode.HighWordFirst).Issues);
            }
            else
            {
                ValidateRawReactionWriteValue(targetType, rule.Value, nameof(rule.Value), issues);
            }
        }

        if (rule.Action == WriteReactionAction.IncrementRegister &&
            (!TryParseFiniteDouble(rule.Value, out var incrementStep) || incrementStep <= 0))
        {
            issues.Add(new(nameof(rule.Value), "Increment step must be greater than zero."));
        }

        AddRangeIssue(issues, nameof(rule.DelayMs), rule.DelayMs, 0, 600_000);
        return new(rule, issues);
    }

    public static ValidationResult<string> ValidateWatchValue(
        WatchItem watch,
        string value,
        ByteOrderMode byteOrder,
        WordOrderMode wordOrder)
    {
        var issues = new List<ValidationIssue>();
        var watchValidation = ValidateWatch(watch);
        issues.AddRange(watchValidation.Issues);
        if (watchValidation.NormalizedValue.DataType is WatchDataTypes.Float32 or WatchDataTypes.Double &&
            !TryParseFiniteDouble(value, out _))
        {
            issues.Add(new("Value", "Value must be finite."));
        }

        if (issues.Count == 0)
        {
            try
            {
                var store = new ModbusDataStore(MemoryImage.CreateDefault());
                var normalized = watchValidation.NormalizedValue;
                store.WriteFormattedWatchValue(
                    normalized.Area,
                    normalized.Address,
                    normalized.DataType,
                    normalized.Count,
                    normalized.StringFormat,
                    value,
                    byteOrder,
                    wordOrder,
                    markAccess: false);
            }
            catch (Exception ex) when (ex is ModbusException or InvalidOperationException or FormatException or OverflowException or ArgumentException)
            {
                issues.Add(new("Value", ex.Message));
            }
        }

        return new(value, issues);
    }

    public static IReadOnlyList<ValidationIssue> ValidateProject(ProjectModel project)
    {
        var issues = new List<ValidationIssue>();
        AddPrefixed(issues, "Mcp", ValidateMcpSettings(project.Mcp).Issues);

        for (var serverIndex = 0; serverIndex < project.Servers.Count; serverIndex++)
        {
            var server = project.Servers[serverIndex];
            AddPrefixed(issues, $"Servers[{serverIndex}]", ValidateServerSettings(server).Issues);
            for (var watchIndex = 0; watchIndex < server.WatchItems.Count; watchIndex++)
            {
                AddPrefixed(
                    issues,
                    $"Servers[{serverIndex}].WatchItems[{watchIndex}]",
                    ValidateWatch(server.WatchItems[watchIndex]).Issues);
            }

            var duplicateNames = server.WatchItems
                .GroupBy(watch => watch.Name, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key);
            foreach (var duplicateName in duplicateNames)
            {
                issues.Add(new($"Servers[{serverIndex}].WatchItems", $"Duplicate watch name '{duplicateName}'."));
            }

            for (var index = 0; index < server.SimulationRules.Count; index++)
            {
                AddPrefixed(issues, $"Servers[{serverIndex}].SimulationRules[{index}]", ValidateSimulationRule(server.SimulationRules[index], server.WatchItems).Issues);
            }

            for (var index = 0; index < server.FaultRules.Count; index++)
            {
                AddPrefixed(issues, $"Servers[{serverIndex}].FaultRules[{index}]", ValidateFaultRule(server.FaultRules[index]).Issues);
            }

            for (var index = 0; index < server.WriteReactionRules.Count; index++)
            {
                AddPrefixed(issues, $"Servers[{serverIndex}].WriteReactionRules[{index}]", ValidateReaction(server.WriteReactionRules[index], server.WatchItems).Issues);
            }
        }

        return issues;
    }

    public static void ThrowIfInvalid<T>(ValidationResult<T> result)
    {
        if (!result.IsValid)
        {
            throw new DomainValidationException(result.Issues);
        }
    }

    private static string ResolveEndpointType(
        WriteReactionEndpointKind kind,
        MemoryArea area,
        int address,
        string watchName,
        IReadOnlyList<WatchItem>? watches,
        string prefix,
        ICollection<ValidationIssue> issues,
        out WatchItem? watch)
    {
        watch = null;
        if (kind == WriteReactionEndpointKind.Watch)
        {
            watch = ResolveUniqueWatch(watches, watchName, $"{prefix}WatchName", issues);
            return watch?.DataType ?? WatchDataTypes.UInt16;
        }

        if (address is < 0 or >= MemorySize)
        {
            issues.Add(new($"{prefix}Address", "Address must be between 0 and 9999."));
        }

        return area is MemoryArea.Coils or MemoryArea.DiscreteInputs ? WatchDataTypes.Bool : WatchDataTypes.UInt16;
    }

    private static WatchItem? ResolveUniqueWatch(
        IReadOnlyList<WatchItem>? watches,
        string name,
        string field,
        ICollection<ValidationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            issues.Add(new(field, "A watch target is required."));
            return null;
        }

        var matches = watches?.Where(watch => string.Equals(watch.Name, name, StringComparison.OrdinalIgnoreCase)).ToList() ?? [];
        if (matches.Count == 0)
        {
            issues.Add(new(field, $"Watch '{name}' was not found."));
            return null;
        }

        if (matches.Count > 1)
        {
            issues.Add(new(field, $"Watch '{name}' is ambiguous because the name is duplicated."));
            return null;
        }

        return matches[0];
    }

    private static void ValidateReactionValue(
        string dataType,
        string value,
        string field,
        bool allowString,
        ICollection<ValidationIssue> issues)
    {
        if (dataType == WatchDataTypes.String)
        {
            if (!allowString && value is null)
            {
                issues.Add(new(field, "A string value is required."));
            }

            return;
        }

        if (dataType == WatchDataTypes.Bool)
        {
            if (!TryParseBoolLike(value, out _))
            {
                issues.Add(new(field, "Value must be true/false or 1/0."));
            }

            return;
        }

        if (!TryParseFiniteDouble(value, out _))
        {
            issues.Add(new(field, "Value must be a finite number."));
        }
    }

    private static void ValidateRawReactionWriteValue(
        string dataType,
        string value,
        string field,
        ICollection<ValidationIssue> issues)
    {
        if (dataType == WatchDataTypes.Bool)
        {
            if (!TryParseBoolLike(value, out _))
            {
                issues.Add(new(field, "Value must be true/false or 1/0."));
            }

            return;
        }

        if (!ushort.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            issues.Add(new(field, "Raw register writes require an unsigned 16-bit integer between 0 and 65535."));
        }
    }

    private static bool TryParseBoolLike(string value, out bool result)
    {
        if (bool.TryParse(value, out result))
        {
            return true;
        }

        if (value.Trim() == "1")
        {
            result = true;
            return true;
        }

        if (value.Trim() == "0")
        {
            result = false;
            return true;
        }

        result = false;
        return false;
    }

    private static bool TryParseFiniteDouble(string value, out double result)
    {
        var parsed = double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out result) ||
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
        return parsed && !double.IsNaN(result) && !double.IsInfinity(result);
    }

    private static int GetWatchRangeLength(WatchItem watch)
    {
        if (watch.Area is MemoryArea.Coils or MemoryArea.DiscreteInputs)
        {
            return 1;
        }

        return WatchDataTypes.IsVariableCount(watch.DataType)
            ? Math.Clamp(watch.Count, 1, 125)
            : WatchDataTypes.RegisterCount(watch.DataType);
    }

    private static bool UsesBounds(SimulationMode mode)
    {
        return mode is SimulationMode.Counter or SimulationMode.Sine or SimulationMode.Random or SimulationMode.Ramp or
            SimulationMode.SquareWave or SimulationMode.Pulse or SimulationMode.Sawtooth;
    }

    private static void ValidateAddressRange(
        int start,
        int count,
        string startField,
        string countField,
        ICollection<ValidationIssue> issues)
    {
        if (start is < 0 or >= MemorySize)
        {
            issues.Add(new(startField, "Start address must be between 0 and 9999."));
        }

        if (count < 1)
        {
            issues.Add(new(countField, "Count must be at least 1."));
        }
        else if (start >= 0 && start + count > MemorySize)
        {
            issues.Add(new(countField, "Range exceeds the available 0..9999 address space."));
        }
    }

    private static void ValidateFinite(double value, string field, ICollection<ValidationIssue> issues)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            issues.Add(new(field, "Value must be finite."));
        }
    }

    private static void AddRangeIssue(
        ICollection<ValidationIssue> issues,
        string field,
        long value,
        long minimum,
        long maximum)
    {
        if (value < minimum || value > maximum)
        {
            issues.Add(new(field, $"Value must be between {minimum} and {maximum}."));
        }
    }

    private static void ValidateEnum<TEnum>(
        ICollection<ValidationIssue> issues,
        string field,
        TEnum value)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            issues.Add(new(field, $"{value} is not a supported value."));
        }
    }

    private static void AddPrefixed(
        ICollection<ValidationIssue> target,
        string prefix,
        IEnumerable<ValidationIssue> issues)
    {
        foreach (var issue in issues)
        {
            target.Add(new($"{prefix}.{issue.Field}", issue.Message));
        }
    }
}
