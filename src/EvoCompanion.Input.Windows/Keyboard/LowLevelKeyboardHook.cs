using System.Diagnostics;
using System.Threading.Channels;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Timing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace EvoCompanion.Input.Windows.Keyboard;

public sealed class LowLevelKeyboardHook : IRawInputSource
{
    private const string KeyboardDeviceId = "keyboard";

    private readonly Channel<RawInputEvent> _channel = Channel.CreateBounded<RawInputEvent>(
        new BoundedChannelOptions(512)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.DropOldest
        });

    private readonly HOOKPROC _hookProc;
    private readonly IClock? _clock;
    private readonly long _startTimestamp = Stopwatch.GetTimestamp();

    private Thread? _hookThread;
    private Thread? _dispatchThread;
    private uint _hookThreadId;
    private volatile bool _running;
    private bool _disposed;

    public LowLevelKeyboardHook(IClock? clock = null)
    {
        _clock = clock;
        // Keep delegate alive in a field for the lifetime of the hook.
        _hookProc = HookCallback;
    }

    public string Name => "KeyboardHook";
    public event Action<RawInputEvent>? InputReceived;

    public void Start()
    {
        if (_running || _disposed)
        {
            return;
        }

        _running = true;

        _dispatchThread = new Thread(DispatchLoop)
        {
            IsBackground = true,
            Name = "EvoCompanion.KeyboardDispatch"
        };
        _dispatchThread.Start();

        var ready = new ManualResetEventSlim(false);
        _hookThread = new Thread(() => HookMessageLoop(ready))
        {
            IsBackground = true,
            Name = "EvoCompanion.KeyboardHook"
        };
        _hookThread.Start();
        ready.Wait(TimeSpan.FromSeconds(2));
        ready.Dispose();
    }

    public void Stop()
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        var tid = Volatile.Read(ref _hookThreadId);
        if (tid != 0)
        {
            PInvoke.PostThreadMessage(tid, PInvoke.WM_QUIT, default, default);
        }

        _hookThread?.Join(TimeSpan.FromSeconds(2));
        _hookThread = null;

        _channel.Writer.TryComplete();
        _dispatchThread?.Join(TimeSpan.FromSeconds(2));
        _dispatchThread = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
    }

    private void HookMessageLoop(ManualResetEventSlim ready)
    {
        Volatile.Write(ref _hookThreadId, PInvoke.GetCurrentThreadId());

        using var hMod = PInvoke.GetModuleHandle((string?)null);
        using var hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, _hookProc, hMod, 0);
        ready.Set();

        if (hook.IsInvalid)
        {
            return;
        }

        while (PInvoke.GetMessage(out var msg, HWND.Null, 0, 0) > 0)
        {
            PInvoke.TranslateMessage(in msg);
            PInvoke.DispatchMessage(in msg);
        }
    }

    private void DispatchLoop()
    {
        var reader = _channel.Reader;
        try
        {
            while (reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
            {
                while (reader.TryRead(out var ev))
                {
                    InputReceived?.Invoke(ev);
                }
            }
        }
        catch
        {
            // Channel completed or shutdown
        }
    }

    // S6: Hot callback - no logging, no locks, no allocations, ignore LLKHF_INJECTED, return < 1 ms.
    private unsafe LRESULT HookCallback(int nCode, WPARAM wParam, LPARAM lParam)
    {
        if (nCode >= 0)
        {
            var kb = (KBDLLHOOKSTRUCT*)lParam.Value;
            if ((kb->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_INJECTED) == 0)
            {
                var msg = (uint)wParam.Value;
                var isDown = msg == PInvoke.WM_KEYDOWN || msg == PInvoke.WM_SYSKEYDOWN;
                var isUp = msg == PInvoke.WM_KEYUP || msg == PInvoke.WM_SYSKEYUP;

                if (isDown || isUp)
                {
                    var extended = (kb->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_EXTENDED) != 0;
                    var now = _clock is not null
                        ? _clock.Now
                        : Stopwatch.GetElapsedTime(_startTimestamp).TotalSeconds;
                    _channel.Writer.TryWrite(new RawInputEvent(
                        RawInputSourceKind.Key,
                        KeyboardDeviceId,
                        (int)kb->scanCode,
                        isDown ? 1f : 0f,
                        now,
                        extended));
                }
            }
        }

        return PInvoke.CallNextHookEx(HHOOK.Null, nCode, wParam, lParam);
    }
}
