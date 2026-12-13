using System.Globalization;
using EvoCompanion.Core.Actions;
using EvoCompanion.Input.Windows.Output;

namespace EvoCompanion.Probe;

public static class OutputTestMode
{
    public static int Run(string kind, string bindingArg, CancellationToken ct)
    {
        using var emitter = CompositeEmitter.CreateDefault();
        Console.WriteLine($"=== EvoCompanion Probe: Output Test ({kind} {bindingArg}) ===");
        Console.WriteLine($"vJoy available: {emitter.IsVJoyAvailable}");
        Console.WriteLine("Pulsing every 2 seconds (Ctrl+C to stop and release all)...");

        try
        {
            if (string.Equals(kind, "key", StringComparison.OrdinalIgnoreCase))
            {
                var scanCode = ParseUShort(bindingArg);
                while (!ct.IsCancellationRequested)
                {
                    Console.WriteLine($"[OUT] KeyDown scan=0x{scanCode:X2}");
                    emitter.KeyDown(scanCode, extended: false);
                    if (ct.WaitHandle.WaitOne(60))
                    {
                        break;
                    }

                    emitter.KeyUp(scanCode, extended: false);
                    Console.WriteLine($"[OUT] KeyUp   scan=0x{scanCode:X2}");
                    if (ct.WaitHandle.WaitOne(1940))
                    {
                        break;
                    }
                }
            }
            else if (string.Equals(kind, "vjoy", StringComparison.OrdinalIgnoreCase))
            {
                var parts = bindingArg.Split(':', StringSplitOptions.RemoveEmptyEntries);
                var dev = parts.Length > 0 ? uint.Parse(parts[0], CultureInfo.InvariantCulture) : 1u;
                var btn = parts.Length > 1 ? uint.Parse(parts[1], CultureInfo.InvariantCulture) : 1u;

                while (!ct.IsCancellationRequested)
                {
                    Console.WriteLine($"[OUT] vJoy dev={dev} btn={btn} DOWN");
                    emitter.SetVJoyButton(dev, btn, true);
                    if (ct.WaitHandle.WaitOne(80))
                    {
                        break;
                    }

                    emitter.SetVJoyButton(dev, btn, false);
                    Console.WriteLine($"[OUT] vJoy dev={dev} btn={btn} UP");
                    if (ct.WaitHandle.WaitOne(1920))
                    {
                        break;
                    }
                }
            }
            else
            {
                Console.Error.WriteLine("Usage: --test-output key <scanCodeHexOrDec> | --test-output vjoy <device:button>");
                return 2;
            }
        }
        finally
        {
            emitter.ReleaseAll();
            Console.WriteLine("Released all outputs.");
        }

        return 0;
    }

    private static ushort ParseUShort(string text)
    {
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return ushort.Parse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        return ushort.Parse(text, CultureInfo.InvariantCulture);
    }
}
