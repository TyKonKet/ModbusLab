using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using ModbusLab.Models;
using ModbusLab.Runtime;
using ModbusLab.ViewModels;

namespace ModbusLab.Tests;

public sealed class StartupMemoryAcceptanceTests
{
    [Fact]
    public void KeepLastStatePreservesWritesAcrossRepeatedStartupApplications()
    {
        var profile = ServerProfile.CreateDefault("Keep", "127.0.0.1", 1502);
        profile.StartupMemoryMode = StartupMemoryMode.KeepLastState;
        var memory = profile.Memory;
        var runtime = new ServerRuntime(profile);

        runtime.Store.WriteRegister(MemoryArea.HoldingRegisters, 4, 1234, markAccess: false);
        MainWindowViewModel.ApplyStartupMemory(runtime);
        MainWindowViewModel.ApplyStartupMemory(runtime);

        Assert.Same(memory, profile.Memory);
        Assert.Equal((ushort)1234, runtime.Store.ReadRegisters(MemoryArea.HoldingRegisters, 4, 1, markAccess: false)[0]);
        Assert.Equal((ushort)1234, profile.Memory.HoldingRegisters[4]);
    }

    [Fact]
    public async Task SnapshotIsConsistentWithConcurrentBlockWrites()
    {
        var store = new ModbusDataStore(MemoryImage.CreateDefault());
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writer = Task.Run(() =>
        {
            started.SetResult();
            for (var index = 0; index < 20_000; index++)
            {
                var value = index % 2 == 0 ? (ushort)0xAAAA : (ushort)0x5555;
                store.WriteRegisters(MemoryArea.HoldingRegisters, 0, [value, value], markAccess: false);
            }
        });

        await started.Task;
        do
        {
            var snapshot = store.CreateMemorySnapshot();
            Assert.Equal(snapshot.HoldingRegisters[0], snapshot.HoldingRegisters[1]);
        }
        while (!writer.IsCompleted);

        await writer;
    }
}

[Collection(ModbusTcpCollection.Name)]
public sealed class ResponseDelayAcceptanceTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(80, 55)]
    public async Task SuccessfulResponsesIncludeTheConfiguredGlobalDelay(int delayMs, int minimumElapsedMs)
    {
        var profile = ServerProfile.CreateDefault("Delay", "127.0.0.1", GetFreePort());
        profile.ResponseDelayMs = delayMs;
        var runtime = new ServerRuntime(profile);
        await runtime.Server.StartAsync();
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var response = await SendRequestAsync(profile.Port, [3, 0, 0, 0, 1]);
            stopwatch.Stop();

            Assert.Equal(new byte[] { 3, 2, 0, 0 }, response);
            Assert.InRange(stopwatch.ElapsedMilliseconds, minimumElapsedMs, 2_000);
            if (delayMs > 0)
            {
                Assert.True(runtime.Server.GetMetricsSnapshot().LastLatencyMs >= minimumElapsedMs);
            }
        }
        finally
        {
            runtime.Server.Stop();
        }
    }

    [Fact]
    public async Task StopCancelsARequestWaitingInGlobalDelay()
    {
        var profile = ServerProfile.CreateDefault("Cancellation", "127.0.0.1", GetFreePort());
        profile.ResponseDelayMs = 5_000;
        var runtime = new ServerRuntime(profile);
        await runtime.Server.StartAsync();
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, profile.Port).WaitAsync(TimeSpan.FromSeconds(2));
        await using var stream = client.GetStream();
        await stream.WriteAsync(BuildRequest([3, 0, 0, 0, 1]));
        var readTask = stream.ReadAsync(new byte[1]).AsTask();
        await Task.Delay(100);

        var stopwatch = Stopwatch.StartNew();
        runtime.Server.Stop();
        try
        {
            _ = await readTask.WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            // Closing a delayed connection may surface as EOF or a platform-specific socket error.
        }

        stopwatch.Stop();
        Assert.InRange(stopwatch.ElapsedMilliseconds, 0, 1_900);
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
        var response = new byte[length - 1];
        await ReadExactAsync(stream, response);
        return response;
    }

    private static byte[] BuildRequest(byte[] pdu)
    {
        var request = new byte[7 + pdu.Length];
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(0, 2), 1);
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
public sealed class SimulationAndReactionAcceptanceTests
{
    [Fact]
    public async Task AddressSimulationWritesTheWholeRangeAndInvokesLocalReactionsOnce()
    {
        var profile = ServerProfile.CreateDefault("Block", "127.0.0.1", 1502);
        profile.ReactionTriggerScope = WriteReactionTriggerScope.ClientAndLocalWrites;
        profile.WatchItems.Add(new WatchItem
        {
            Name = "Range",
            Area = MemoryArea.HoldingRegisters,
            Address = 0,
            DataType = WatchDataTypes.String,
            Count = 3
        });
        var simulation = new SimulationRule
        {
            Area = MemoryArea.HoldingRegisters,
            StartAddress = 0,
            Count = 3,
            Mode = SimulationMode.Constant,
            Minimum = 7,
            Maximum = 7,
            PeriodMs = 50,
            MaxHits = 1
        };
        var reaction = new WriteReactionRule
        {
            TriggerKind = WriteReactionEndpointKind.Watch,
            TriggerWatchName = "Range",
            MatchValue = "",
            Action = WriteReactionAction.WriteValue,
            TargetArea = MemoryArea.HoldingRegisters,
            TargetAddress = 10,
            Value = "9"
        };
        profile.SimulationRules.Add(simulation);
        profile.WriteReactionRules.Add(reaction);
        var runtime = new ServerRuntime(profile);

        runtime.Simulator.Start();
        try
        {
            await WaitUntilAsync(() => simulation.HitCount == 1 && reaction.HitCount > 0);
        }
        finally
        {
            runtime.Simulator.Stop();
        }

        Assert.Equal(new ushort[] { 7, 7, 7 }, runtime.Store.ReadRegisters(MemoryArea.HoldingRegisters, 0, 3, markAccess: false));
        Assert.Equal(1, reaction.HitCount);
        Assert.Equal((ushort)9, runtime.Store.ReadRegisters(MemoryArea.HoldingRegisters, 10, 1, markAccess: false)[0]);
    }

    [Fact]
    public async Task WatchSimulationUsesTypedWatchSemantics()
    {
        var profile = ServerProfile.CreateDefault("Watch", "127.0.0.1", 1502);
        profile.WatchItems.Add(new WatchItem
        {
            Name = "Typed counter",
            Area = MemoryArea.HoldingRegisters,
            Address = 20,
            DataType = WatchDataTypes.UInt32,
            Count = 2
        });
        var simulation = new SimulationRule
        {
            TargetKind = SimulationTargetKind.Watch,
            TargetWatchName = "Typed counter",
            Mode = SimulationMode.Constant,
            Minimum = 65_537,
            Maximum = 65_537,
            PeriodMs = 50,
            MaxHits = 1
        };
        profile.SimulationRules.Add(simulation);
        var runtime = new ServerRuntime(profile);

        runtime.Simulator.Start();
        try
        {
            await WaitUntilAsync(() => runtime.Store.ReadFormattedWatchValue(
                MemoryArea.HoldingRegisters,
                20,
                WatchDataTypes.UInt32,
                2,
                WatchStringFormats.AsciiTwoCharsPerRegister,
                profile.ByteOrder,
                profile.WordOrder,
                markAccess: false) == "65537");
        }
        finally
        {
            runtime.Simulator.Stop();
        }

        Assert.Equal(
            "65537",
            runtime.Store.ReadFormattedWatchValue(
                MemoryArea.HoldingRegisters,
                20,
                WatchDataTypes.UInt32,
                2,
                WatchStringFormats.AsciiTwoCharsPerRegister,
                profile.ByteOrder,
                profile.WordOrder,
                markAccess: false));
    }

    [Theory]
    [InlineData(WriteReactionTriggerScope.ClientWritesOnly, false, false)]
    [InlineData(WriteReactionTriggerScope.ClientAndLocalWrites, true, true)]
    [InlineData(WriteReactionTriggerScope.ClientAndLocalWritesWhenRunning, false, true)]
    public async Task LocalReactionScopesHonorStoppedAndRunningState(
        WriteReactionTriggerScope scope,
        bool expectedWhileStopped,
        bool expectedWhileRunning)
    {
        Assert.Equal(expectedWhileStopped, await ApplyLocalReactionAsync(scope, running: false));
        Assert.Equal(expectedWhileRunning, await ApplyLocalReactionAsync(scope, running: true));
    }

    private static async Task<bool> ApplyLocalReactionAsync(WriteReactionTriggerScope scope, bool running)
    {
        var profile = ServerProfile.CreateDefault("Scope", "127.0.0.1", GetFreePort());
        profile.ReactionTriggerScope = scope;
        profile.WriteReactionRules.Add(new WriteReactionRule
        {
            TriggerArea = MemoryArea.HoldingRegisters,
            TriggerAddress = 0,
            MatchValue = "1",
            Action = WriteReactionAction.WriteValue,
            TargetArea = MemoryArea.HoldingRegisters,
            TargetAddress = 1,
            Value = "1"
        });
        var runtime = new ServerRuntime(profile);
        if (running)
        {
            await runtime.Server.StartAsync();
        }

        try
        {
            runtime.Store.WriteRegister(MemoryArea.HoldingRegisters, 0, 1, markAccess: false);
            runtime.Server.ApplyLocalWriteReactions(MemoryArea.HoldingRegisters, 0, 1);
            return runtime.Store.ReadRegisters(MemoryArea.HoldingRegisters, 1, 1, markAccess: false)[0] == 1;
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

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition() && stopwatch.Elapsed < TimeSpan.FromSeconds(2))
        {
            await Task.Delay(20);
        }

        Assert.True(condition(), "Timed out waiting for simulation activity.");
    }
}
