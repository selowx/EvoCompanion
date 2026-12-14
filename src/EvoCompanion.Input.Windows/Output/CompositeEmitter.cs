using EvoCompanion.Core.Actions;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Input.Windows.Output;

public sealed class CompositeEmitter : IOutputEmitter
{
    private readonly IOutputEmitter _keyboard;
    private readonly IOutputEmitter _vjoy;

    public CompositeEmitter(IOutputEmitter keyboard, IOutputEmitter vjoy)
    {
        _keyboard = keyboard ?? throw new ArgumentNullException(nameof(keyboard));
        _vjoy = vjoy ?? throw new ArgumentNullException(nameof(vjoy));
    }

    public static CompositeEmitter CreateDefault(ILogger? logger = null)
    {
        return new CompositeEmitter(new SendInputEmitter(logger), new VJoyEmitter(logger));
    }

    public bool IsAvailable => _vjoy.IsAvailable;
    public bool IsVJoyAvailable => _vjoy.IsAvailable;

    public void KeyDown(ushort scanCode, bool extended) => _keyboard.KeyDown(scanCode, extended);

    public void KeyUp(ushort scanCode, bool extended) => _keyboard.KeyUp(scanCode, extended);

    public void SetVJoyButton(uint device, uint button, bool pressed) =>
        _vjoy.SetVJoyButton(device, button, pressed);

    public void SetVJoyAxis(uint device, int axis, float value) =>
        _vjoy.SetVJoyAxis(device, axis, value);

    public void ReleaseAll()
    {
        _keyboard.ReleaseAll();
        _vjoy.ReleaseAll();
    }

    public void Dispose()
    {
        _keyboard.Dispose();
        _vjoy.Dispose();
    }
}
