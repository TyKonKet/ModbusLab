using ModbusLab.Runtime;
using System.ComponentModel;
using System.Windows.Media;

namespace ModbusLab.ViewModels;

public sealed class ServerInstanceViewModel(ServerRuntime runtime) : INotifyPropertyChanged
{
    public ServerRuntime Runtime { get; } = runtime;

    public string DisplayName => $"{(Runtime.Server.IsRunning ? "[RUN]" : "[STOP]")} {Runtime.Profile.Name}  {Runtime.Profile.Endpoint} {(Runtime.Profile.UnitId.HasValue ? Runtime.Profile.UnitId.Value : "any")}";
    public string Name => Runtime.Profile.Name;
    public string Endpoint => Runtime.Profile.Endpoint;
    public string UnitLabel => $"unit {(Runtime.Profile.UnitId.HasValue ? Runtime.Profile.UnitId.Value : "any")}";
    public Brush StatusBrush => Runtime.Server.IsRunning ? Brushes.LimeGreen : Brushes.Gray;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Refresh()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayName)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Endpoint)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UnitLabel)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusBrush)));
    }
}
