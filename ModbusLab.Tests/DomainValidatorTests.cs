using ModbusLab.Models;
using ModbusLab.Validation;

namespace ModbusLab.Tests;

public sealed class DomainValidatorTests
{
    [Fact]
    public void WatchNamesMustBeUniqueIgnoringCase()
    {
        var existing = new WatchItem { Name = "Temperature" };
        var candidate = new WatchItem { Name = "temperature" };

        var result = DomainValidator.ValidateWatch(candidate, [existing]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Field == nameof(WatchItem.Name));
    }

    [Fact]
    public void MissingWatchTargetMakesSimulationInvalid()
    {
        var rule = new SimulationRule
        {
            TargetKind = SimulationTargetKind.Watch,
            TargetWatchName = "Missing",
            Mode = SimulationMode.Counter,
            PeriodMs = 1000
        };

        var result = DomainValidator.ValidateSimulationRule(rule, []);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Field == nameof(SimulationRule.TargetWatchName));
    }

    [Fact]
    public void NumericSimulationModeIsRejectedForBitTargets()
    {
        var rule = new SimulationRule
        {
            Area = MemoryArea.Coils,
            Mode = SimulationMode.Sine,
            PeriodMs = 1000
        };

        var result = DomainValidator.ValidateSimulationRule(rule);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Field == nameof(SimulationRule.Mode));
    }

    [Fact]
    public void MaskWriteRegisterIsAValidFaultFunction()
    {
        var rule = new FaultRule
        {
            FunctionCode = 22,
            StartAddress = 0,
            EndAddress = 10
        };

        Assert.True(DomainValidator.ValidateFaultRule(rule).IsValid);
    }

    [Fact]
    public void StringReactionCannotIncrementItsTarget()
    {
        var watch = new WatchItem
        {
            Name = "Status",
            Area = MemoryArea.HoldingRegisters,
            Address = 0,
            DataType = WatchDataTypes.String,
            Count = 4
        };
        var reaction = new WriteReactionRule
        {
            TriggerArea = MemoryArea.HoldingRegisters,
            TriggerAddress = 0,
            MatchValue = "",
            Action = WriteReactionAction.IncrementRegister,
            TargetKind = WriteReactionEndpointKind.Watch,
            TargetWatchName = watch.Name,
            Value = "1"
        };

        var result = DomainValidator.ValidateReaction(reaction, [watch]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Field == nameof(WriteReactionRule.Action));
    }

    [Fact]
    public void ProjectValidationReportsLegacyDuplicateWatchesWithoutChangingThem()
    {
        var profile = ServerProfile.CreateDefault("Server", "127.0.0.1", 1502);
        profile.WatchItems.Add(new WatchItem { Name = "Duplicate" });
        profile.WatchItems.Add(new WatchItem { Name = "duplicate" });
        var project = new ProjectModel { Servers = [profile] };

        var issues = DomainValidator.ValidateProject(project);

        Assert.Contains(issues, issue => issue.Message.Contains("Duplicate watch name", StringComparison.Ordinal));
        Assert.Equal(new[] { "Duplicate", "duplicate" }, profile.WatchItems.Select(watch => watch.Name));
    }

    [Fact]
    public void ServerSettingsRequireAValidBindAddressAndSnapshot()
    {
        var profile = ServerProfile.CreateDefault("Server", "not-an-ip", 1502);
        profile.StartupMemoryMode = StartupMemoryMode.RestoreSnapshot;

        var result = DomainValidator.ValidateServerSettings(profile);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Field == nameof(ServerProfile.BindAddress));
        Assert.Contains(result.Issues, issue => issue.Field == nameof(ServerProfile.StartupSnapshot));
    }
}
