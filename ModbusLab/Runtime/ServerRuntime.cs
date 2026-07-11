using ModbusLab.Models;

namespace ModbusLab.Runtime;
public sealed class ServerRuntime
{
    public ServerRuntime(ServerProfile profile)
    {
        Profile = profile;
        Store = new ModbusDataStore(profile.Memory);
        Server = new ModbusTcpServer(profile, Store);
        Simulator = new SimulationEngine(profile, Store, Server);
    }

    public ServerProfile Profile { get; }
    public ModbusDataStore Store { get; }
    public ModbusTcpServer Server { get; }
    public SimulationEngine Simulator { get; }
    public bool SimulationRequested { get; set; }
}

