using ModbusLab.Mcp;
using ModbusLab.Models;
using ModbusLab.ViewModels;
using System.Text.Json;
using System.Windows.Threading;

namespace ModbusLab.Tests;

public sealed class McpValidationTests
{
    [Fact]
    public async Task DedicatedValidationReturnsStructuredErrorsWhileDryRunMutationFails()
    {
        await RunWithDispatcherAsync(async dispatcher =>
        {
            var profile = ServerProfile.CreateDefault("Server", "127.0.0.1", 1502);
            var viewModel = new MainWindowViewModel(new ProjectModel { Servers = [profile] });
            viewModel.InitializeRuntimes();
            viewModel.SelectedRuntime = viewModel.Runtimes[profile.Id];
            var facade = new ModbusLabMcpFacade(viewModel, dispatcher);
            const string payload = """
                {
                  "TargetKind": "Watch",
                  "TargetWatchName": "Missing",
                  "Mode": "Counter",
                  "PeriodMs": 1000
                }
                """;

            var validationJson = await facade.ValidateRulePayloadAsync("simulation", payload, CancellationToken.None);
            using var validation = JsonDocument.Parse(validationJson);
            Assert.True(validation.RootElement.GetProperty("ok").GetBoolean());
            Assert.False(validation.RootElement.GetProperty("result").GetProperty("valid").GetBoolean());
            Assert.NotEmpty(validation.RootElement.GetProperty("result").GetProperty("errors").EnumerateArray());

            var mutationJson = await facade.UpsertSimulationRuleAsync(null, payload, -1, dryRun: true, CancellationToken.None);
            using var mutation = JsonDocument.Parse(mutationJson);
            Assert.False(mutation.RootElement.GetProperty("ok").GetBoolean());
            Assert.True(mutation.RootElement.GetProperty("dryRun").GetBoolean());
        });
    }

    private static async Task RunWithDispatcherAsync(Func<Dispatcher, Task> action)
    {
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var dispatcher = await ready.Task.WaitAsync(TimeSpan.FromSeconds(2));
        try
        {
            await action(dispatcher);
        }
        finally
        {
            dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
            thread.Join(TimeSpan.FromSeconds(2));
        }
    }
}
