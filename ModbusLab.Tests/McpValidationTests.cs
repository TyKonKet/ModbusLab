using ModbusLab.Mcp;
using ModbusLab.Models;
using ModbusLab.ViewModels;
using System.Text.Json;
using System.Windows.Threading;

namespace ModbusLab.Tests;

[Collection(ModbusTcpCollection.Name)]
public sealed class McpValidationTests
{
    [Fact]
    public void McpDefaultsAreDisabledTokenProtectedAndReadOnly()
    {
        var defaults = new McpSettings();
        var missingProperties = JsonSerializer.Deserialize<McpSettings>("{}", ProjectStore.JsonOptions);

        Assert.False(defaults.Enabled);
        Assert.True(defaults.RequireToken);
        Assert.False(defaults.AllowMutations);
        Assert.NotNull(missingProperties);
        Assert.False(missingProperties.Enabled);
        Assert.True(missingProperties.RequireToken);
        Assert.False(missingProperties.AllowMutations);
    }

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

    [Fact]
    public async Task ReadOnlyMcpAllowsReadsAndDryRunsButCannotElevateItself()
    {
        ProjectStore.SuppressSave = true;
        try
        {
            await RunWithDispatcherAsync(async dispatcher =>
            {
                var profile = ServerProfile.CreateDefault("Server", "127.0.0.1", 1502);
                var project = new ProjectModel { Servers = [profile] };
                var viewModel = new MainWindowViewModel(project);
                viewModel.InitializeRuntimes();
                var runtime = viewModel.Runtimes[profile.Id];
                viewModel.SelectedRuntime = runtime;
                var facade = new ModbusLabMcpFacade(viewModel, dispatcher);

                using var read = JsonDocument.Parse(await facade.GetProjectSummaryAsync(CancellationToken.None));
                Assert.True(read.RootElement.GetProperty("ok").GetBoolean());

                using var dryRun = JsonDocument.Parse(await facade.CreateServerAsync(
                    "Dry-run server", "127.0.0.1", 1503, dryRun: true, CancellationToken.None));
                Assert.True(dryRun.RootElement.GetProperty("ok").GetBoolean());
                Assert.Single(project.Servers);

                using var invalidServerSettings = JsonDocument.Parse(await facade.UpdateServerSettingsAsync(
                    null, "{ \"Port\": 70000 }", dryRun: true, CancellationToken.None));
                Assert.False(invalidServerSettings.RootElement.GetProperty("ok").GetBoolean());
                Assert.Equal(1502, profile.Port);

                using var invalidMcpSettings = JsonDocument.Parse(await facade.UpdateMcpSettingsAsync(
                    "{ \"Port\": 80 }", restartHost: false, dryRun: true, CancellationToken.None));
                Assert.False(invalidMcpSettings.RootElement.GetProperty("ok").GetBoolean());
                Assert.Equal(8765, project.Mcp.Port);

                using var elevation = JsonDocument.Parse(await facade.UpdateMcpSettingsAsync(
                    "{ \"AllowMutations\": true }", restartHost: false, dryRun: false, CancellationToken.None));
                Assert.False(elevation.RootElement.GetProperty("ok").GetBoolean());
                Assert.False(project.Mcp.AllowMutations);

                project.Mcp.AllowMutations = true; // Models an explicit grant from the local UI.
                using var armSimulation = JsonDocument.Parse(await facade.SetSimulationAsync(
                    null, running: true, dryRun: false, CancellationToken.None));
                Assert.True(armSimulation.RootElement.GetProperty("ok").GetBoolean());
                Assert.True(runtime.SimulationRequested);
                Assert.False(runtime.Simulator.IsRunning);
                viewModel.SetSimulationRequested(runtime, requested: false);

                using var disable = JsonDocument.Parse(await facade.UpdateMcpSettingsAsync(
                    "{ \"AllowMutations\": false }", restartHost: false, dryRun: false, CancellationToken.None));
                Assert.True(disable.RootElement.GetProperty("ok").GetBoolean());
                Assert.False(project.Mcp.AllowMutations);
            });
        }
        finally
        {
            ProjectStore.SuppressSave = false;
        }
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
