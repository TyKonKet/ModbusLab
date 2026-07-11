using ModbusLab.Models;
using ModbusLab.Runtime;
using ModbusLab.ViewModels;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace ModbusLab.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ModbusTcpCollection
{
    public const string Name = "Modbus TCP integration";
}

public sealed class StartupMemoryTests
{
    [Fact]
    public void ClearOnStartupMutatesTheRuntimeMemoryInPlace()
    {
        var profile = ServerProfile.CreateDefault("Test", "127.0.0.1", 1502);
        profile.StartupMemoryMode = StartupMemoryMode.ClearOnStartup;
        profile.Memory.HoldingRegisters[0] = 123;
        var runtime = new ServerRuntime(profile);

        MainWindowViewModel.ApplyStartupMemory(runtime);

        Assert.Equal((ushort)0, runtime.Store.ReadRegisters(MemoryArea.HoldingRegisters, 0, 1, markAccess: false)[0]);
        runtime.Store.WriteRegister(MemoryArea.HoldingRegisters, 0, 456, markAccess: false);
        Assert.Equal((ushort)456, profile.Memory.HoldingRegisters[0]);
    }

    [Fact]
    public void RestoreSnapshotCanBeAppliedRepeatedlyWithoutBreakingMemoryIdentity()
    {
        var profile = ServerProfile.CreateDefault("Test", "127.0.0.1", 1502);
        profile.StartupMemoryMode = StartupMemoryMode.RestoreSnapshot;
        profile.StartupSnapshot = MemoryImage.CreateDefault();
        profile.StartupSnapshot.HoldingRegisters[3] = 900;
        var runtime = new ServerRuntime(profile);

        MainWindowViewModel.ApplyStartupMemory(runtime);
        runtime.Store.WriteRegister(MemoryArea.HoldingRegisters, 3, 1, markAccess: false);
        MainWindowViewModel.ApplyStartupMemory(runtime);

        Assert.Equal((ushort)900, runtime.Store.ReadRegisters(MemoryArea.HoldingRegisters, 3, 1, markAccess: false)[0]);
        Assert.Equal((ushort)900, profile.Memory.HoldingRegisters[3]);
    }

    [Fact]
    public async Task FailedBindDoesNotApplyStartupMemoryPolicy()
    {
        using var occupied = new TcpListener(IPAddress.Loopback, 0);
        occupied.Start();
        var port = ((IPEndPoint)occupied.LocalEndpoint).Port;
        var profile = ServerProfile.CreateDefault("Test", "127.0.0.1", port);
        profile.StartupMemoryMode = StartupMemoryMode.ClearOnStartup;
        profile.Memory.HoldingRegisters[0] = 77;
        var project = new ProjectModel { Servers = [profile] };
        var viewModel = new MainWindowViewModel(project);
        viewModel.InitializeRuntimes();
        var runtime = viewModel.Runtimes[profile.Id];

        var error = await viewModel.StartRuntimeAsync(runtime);

        Assert.NotNull(error);
        Assert.Equal((ushort)77, profile.Memory.HoldingRegisters[0]);
        Assert.Equal((ushort)77, runtime.Store.ReadRegisters(MemoryArea.HoldingRegisters, 0, 1, markAccess: false)[0]);
    }
}

[Collection(ModbusTcpCollection.Name)]
public sealed class ModbusTcpDelayTests
{
    [Fact]
    public async Task GlobalAndFaultDelaysAreAdditiveForExceptionResponses()
    {
        var profile = ServerProfile.CreateDefault("Delay", "127.0.0.1", GetFreePort());
        profile.ResponseDelayMs = 80;
        profile.FaultRules.Add(new FaultRule
        {
            FunctionCode = 3,
            StartAddress = 0,
            EndAddress = 0,
            DelayMs = 80,
            ExceptionCode = 2
        });
        var runtime = new ServerRuntime(profile);
        await runtime.Server.StartAsync();
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var response = await SendRequestAsync(profile.Port, [3, 0, 0, 0, 1]);
            stopwatch.Stop();

            Assert.Equal(new byte[] { 0x83, 0x02 }, response);
            Assert.InRange(stopwatch.ElapsedMilliseconds, 130, 2_000);
        }
        finally
        {
            runtime.Server.Stop();
        }
    }

    [Fact]
    public async Task GlobalDelayAlsoPrecedesFaultConnectionDrops()
    {
        var profile = ServerProfile.CreateDefault("Drop", "127.0.0.1", GetFreePort());
        profile.ResponseDelayMs = 70;
        profile.FaultRules.Add(new FaultRule
        {
            FunctionCode = 3,
            StartAddress = 0,
            EndAddress = 0,
            DelayMs = 70,
            DropConnection = true
        });
        var runtime = new ServerRuntime(profile);
        await runtime.Server.StartAsync();
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, profile.Port).WaitAsync(TimeSpan.FromSeconds(2));
            await using var stream = client.GetStream();
            var request = BuildRequest([3, 0, 0, 0, 1]);
            var stopwatch = Stopwatch.StartNew();
            await stream.WriteAsync(request);
            var buffer = new byte[1];
            var read = await stream.ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(2));
            stopwatch.Stop();

            Assert.Equal(0, read);
            Assert.InRange(stopwatch.ElapsedMilliseconds, 110, 2_000);
        }
        finally
        {
            runtime.Server.Stop();
        }
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task<byte[]> SendRequestAsync(int port, byte[] pdu)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port).WaitAsync(TimeSpan.FromSeconds(2));
        await using var stream = client.GetStream();
        await stream.WriteAsync(BuildRequest(pdu));

        var header = new byte[7];
        await ReadExactAsync(stream, header);
        var length = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(4, 2));
        var responsePdu = new byte[length - 1];
        await ReadExactAsync(stream, responsePdu);
        return responsePdu;
    }

    private static byte[] BuildRequest(byte[] pdu)
    {
        var request = new byte[7 + pdu.Length];
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(0, 2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(2, 2), 0);
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(4, 2), (ushort)(pdu.Length + 1));
        request[6] = 1;
        pdu.CopyTo(request, 7);
        return request;
    }

    private static async Task ReadExactAsync(NetworkStream stream, byte[] buffer)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset)).AsTask().WaitAsync(TimeSpan.FromSeconds(2));
            Assert.NotEqual(0, read);
            offset += read;
        }
    }
}

[Collection(ModbusTcpCollection.Name)]
public sealed class SimulationRuntimeTests
{
    [Fact]
    public async Task AddressSimulationAppliesLocalWriteReactions()
    {
        var profile = ServerProfile.CreateDefault("Simulation", "127.0.0.1", 1502);
        profile.ReactionTriggerScope = WriteReactionTriggerScope.ClientAndLocalWrites;
        profile.SimulationRules.Add(new SimulationRule
        {
            TargetKind = SimulationTargetKind.Address,
            Area = MemoryArea.HoldingRegisters,
            StartAddress = 0,
            Count = 1,
            Mode = SimulationMode.Constant,
            Minimum = 5,
            Maximum = 5,
            PeriodMs = 50
        });
        profile.WriteReactionRules.Add(new WriteReactionRule
        {
            TriggerArea = MemoryArea.HoldingRegisters,
            TriggerAddress = 0,
            MatchValue = "5",
            Action = WriteReactionAction.WriteValue,
            TargetArea = MemoryArea.HoldingRegisters,
            TargetAddress = 1,
            Value = "9"
        });
        var runtime = new ServerRuntime(profile);

        runtime.Simulator.Start();
        try
        {
            await WaitUntilAsync(() => runtime.Store.ReadRegisters(MemoryArea.HoldingRegisters, 1, 1, markAccess: false)[0] == 9);
        }
        finally
        {
            runtime.Simulator.Stop();
        }

        Assert.Equal((ushort)9, runtime.Store.ReadRegisters(MemoryArea.HoldingRegisters, 1, 1, markAccess: false)[0]);
    }

    [Fact]
    public async Task SimulationRequestArmsWhileStoppedAndRestartsWithTheServer()
    {
        var profile = ServerProfile.CreateDefault("Armed", "127.0.0.1", GetFreePort());
        profile.SimulationRules.Add(new SimulationRule
        {
            Area = MemoryArea.HoldingRegisters,
            Mode = SimulationMode.Constant,
            Minimum = 1,
            Maximum = 1,
            PeriodMs = 50
        });
        var project = new ProjectModel { Servers = [profile] };
        var viewModel = new MainWindowViewModel(project);
        viewModel.InitializeRuntimes();
        var runtime = viewModel.Runtimes[profile.Id];

        viewModel.SetSimulationRequested(runtime, requested: true);
        Assert.True(runtime.SimulationRequested);
        Assert.False(runtime.Simulator.IsRunning);

        try
        {
            Assert.Null(await viewModel.StartRuntimeAsync(runtime));
            Assert.True(runtime.Simulator.IsRunning);

            viewModel.StopRuntime(runtime);
            Assert.True(runtime.SimulationRequested);
            Assert.False(runtime.Simulator.IsRunning);

            Assert.Null(await viewModel.StartRuntimeAsync(runtime));
            Assert.True(runtime.Simulator.IsRunning);
        }
        finally
        {
            viewModel.SetSimulationRequested(runtime, requested: false);
            viewModel.StopRuntime(runtime);
        }
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var timeout = Stopwatch.StartNew();
        while (!condition() && timeout.Elapsed < TimeSpan.FromSeconds(2))
        {
            await Task.Delay(25);
        }

        Assert.True(condition(), "Timed out waiting for simulation activity.");
    }
}

public sealed class ReactionRuntimeTests
{
    [Fact]
    public void IncrementReactionUsesConfiguredStepForTypedWatches()
    {
        var profile = ServerProfile.CreateDefault("Reaction", "127.0.0.1", 1502);
        profile.ReactionTriggerScope = WriteReactionTriggerScope.ClientAndLocalWrites;
        profile.WatchItems.Add(new WatchItem
        {
            Name = "Counter",
            Area = MemoryArea.HoldingRegisters,
            Address = 10,
            DataType = WatchDataTypes.UInt32,
            Count = 2
        });
        profile.WriteReactionRules.Add(new WriteReactionRule
        {
            TriggerArea = MemoryArea.HoldingRegisters,
            TriggerAddress = 0,
            MatchValue = "1",
            Action = WriteReactionAction.IncrementRegister,
            TargetKind = WriteReactionEndpointKind.Watch,
            TargetWatchName = "Counter",
            Value = "5"
        });
        var runtime = new ServerRuntime(profile);
        runtime.Store.WriteFormattedWatchValue(
            MemoryArea.HoldingRegisters,
            10,
            WatchDataTypes.UInt32,
            2,
            WatchStringFormats.AsciiTwoCharsPerRegister,
            "65536",
            profile.ByteOrder,
            profile.WordOrder,
            markAccess: false);

        runtime.Store.WriteRegister(MemoryArea.HoldingRegisters, 0, 1, markAccess: false);
        runtime.Server.ApplyLocalWriteReactions(MemoryArea.HoldingRegisters, 0, 1);

        Assert.Equal(
            "65541",
            runtime.Store.ReadFormattedWatchValue(
                MemoryArea.HoldingRegisters,
                10,
                WatchDataTypes.UInt32,
                2,
                WatchStringFormats.AsciiTwoCharsPerRegister,
                profile.ByteOrder,
                profile.WordOrder,
                markAccess: false));
    }
}
