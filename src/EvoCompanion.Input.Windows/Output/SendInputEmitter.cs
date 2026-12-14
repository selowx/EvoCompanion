using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using EvoCompanion.Core.Actions;
using Microsoft.Extensions.Logging;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace EvoCompanion.Input.Windows.Output;

public sealed class SendInputEmitter : IOutputEmitter
{
    private readonly object _sync = new();
    private readonly HashSet<(ushort ScanCode, bool Extended)> _heldKeys = [];
    private readonly ILogger? _logger;
    private long _lastUipiWarnTicks;

    public SendInputEmitter(ILogger? logger = null)
    {
        _logger = logger;
    }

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

    private unsafe void SendScanCode(ushort scanCode, bool extended, bool keyUp)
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

        var sent = PInvoke.SendInput(new ReadOnlySpan<INPUT>(ref input), Unsafe.SizeOf<INPUT>());
        if (sent == 0 && _logger is not null)
        {
            var nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_lastUipiWarnTicks == 0 ||
                System.Diagnostics.Stopwatch.GetElapsedTime(_lastUipiWarnTicks, nowTicks).TotalSeconds >= 10.0)
            {
                _lastUipiWarnTicks = nowTicks;
                var err = Marshal.GetLastWin32Error();
                _logger.LogWarning(
                    "SendInput returned 0 (Win32 error {Err}) for scanCode 0x{Scan:X2}. If AC EVO is running as Administrator, Windows UIPI blocks injected keys unless both run at the same privilege level.",
                    err,
                    scanCode);
            }
        }
    }
}
