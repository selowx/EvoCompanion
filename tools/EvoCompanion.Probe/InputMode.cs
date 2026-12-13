using EvoCompanion.Input.Windows;
using EvoCompanion.Input.Windows.DirectInput;
using EvoCompanion.Input.Windows.Keyboard;

namespace EvoCompanion.Probe;

public static class InputMode
{
    public static int Run(CancellationToken ct)
    {
        Console.WriteLine("=== EvoCompanion Probe: Hardware Input Listener (Passive) ===");
        var devices = DeviceCatalog.EnumerateDevices();
        Console.WriteLine($"Detected {devices.Count} non-vJoy DirectInput device(s):");
        foreach (var d in devices)
        {
            Console.WriteLine($"  - {d.ProductName} | Guid={d.InstanceGuid} | Buttons={d.ButtonCount} Axes={d.AxisCount} POVs={d.PovCount}");
        }

        Console.WriteLine("Listening for raw DirectInput and Keyboard events (Ctrl+C to stop)...");

        using var hidden = new HiddenWindow();
        using var di = new DirectInputListener(hidden);
        using var kb = new LowLevelKeyboardHook();

        di.InputReceived += ev =>
            Console.WriteLine($"[DI]  t={ev.Timestamp:F3}s dev={ev.DeviceId} {ev.SourceKind} idx={ev.Index} val={ev.Value:F3}");
        kb.InputReceived += ev =>
            Console.WriteLine($"[KB]  t={ev.Timestamp:F3}s scan=0x{ev.Index:X2} ext={ev.Extended} val={ev.Value:F0}");

        di.Start();
        kb.Start();

        ct.WaitHandle.WaitOne();

        kb.Stop();
        di.Stop();
        return 0;
    }
}
