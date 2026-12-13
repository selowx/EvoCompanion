using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.DevHost;

public sealed class EchoModule : IModule
{
    private int _lastGear = int.MinValue;

    public ModuleDescriptor Descriptor { get; } = new(
        "echo",
        "Echo Gear Logger",
        new Version(1, 0),
        "Logs gear changes during headless DevHost runs.");

    public void Register(IModuleRegistrar registrar)
    {
    }

    public void Start(IModuleContext context)
    {
        _lastGear = int.MinValue;
    }

    public void OnSessionChanged(SessionInfo session)
    {
        Console.WriteLine($"[echo] Session: {session.CarDisplayName} ({session.CarId}) @ {session.TrackId}");
    }

    public void OnSettingsChanged()
    {
    }

    public void OnTick(in TickContext tick)
    {
        if (tick.Frame.Gear != _lastGear)
        {
            if (_lastGear != int.MinValue)
            {
                Console.WriteLine(
                    $"[echo] t={tick.Time:F2}s Gear {_lastGear} -> {tick.Frame.Gear} | RPM={tick.Frame.Rpm:F0} | Speed={tick.Frame.SpeedKmh:F1} km/h");
            }

            _lastGear = tick.Frame.Gear;
        }
    }

    public void Stop()
    {
    }
}
