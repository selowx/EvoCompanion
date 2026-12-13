using System.Runtime.CompilerServices;
using EvoCompanion.Core.Actions;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace EvoCompanion.Input.Windows.Output;

public sealed class SendInputEmitter : IOutputEmitter
{
    private readonly object _sync = new();
    private readonly HashSet<(ushort ScanCode, bool Extended)> _heldKeys = [];

    public bool IsAvailable => true;

    public void KeyDown(ushort scanCode, bool extended)
    {
        lock (_sync)
        {
            _heldKeys.Add((scanCode, extended));
            SendScanCode(scanCode, extended, keyUp: false);
        }
    }

    public void KeyUp(ushort scanCode, bool extended)
    {
        lock (_sync)
        {
            _heldKeys.Remove((scanCode, extended));
            SendScanCode(scanCode, extended, keyUp: true);
        }
    }

    public void SetVJoyButton(uint device, uint button, bool pressed)
    {
    }

    public void SetVJoyAxis(uint device, int axis, float value)
    {
    }

    public void ReleaseAll()
    {
        lock (_sync)
        {
            foreach (var (scanCode, extended) in _heldKeys)
            {
                SendScanCode(scanCode, extended, keyUp: true);
            }

            _heldKeys.Clear();
        }
    }

    public void Dispose()
    {
        ReleaseAll();
    }

    private static unsafe void SendScanCode(ushort scanCode, bool extended, bool keyUp)
    {
        var flags = KEYBD_EVENT_FLAGS.KEYEVENTF_SCANCODE;
        if (extended)
        {
            flags |= KEYBD_EVENT_FLAGS.KEYEVENTF_EXTENDEDKEY;
        }

        if (keyUp)
        {
            flags |= KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP;
        }

        var input = new INPUT
        {
            type = INPUT_TYPE.INPUT_KEYBOARD,
            Anonymous = new INPUT._Anonymous_e__Union
            {
                ki = new KEYBDINPUT
                {
                    wVk = 0,
                    wScan = scanCode,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = 0
                }
            }
        };

        PInvoke.SendInput(new ReadOnlySpan<INPUT>(ref input), Unsafe.SizeOf<INPUT>());
    }
}
