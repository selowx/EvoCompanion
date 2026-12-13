using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace EvoCompanion.Input.Windows;

public sealed class HiddenWindow : IWindowHandleProvider, IDisposable
{
    private HWND _hwnd;
    private bool _disposed;

    public unsafe HiddenWindow()
    {
        _hwnd = PInvoke.CreateWindowEx(
            WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
            "STATIC",
            "EvoCompanionHiddenInput",
            WINDOW_STYLE.WS_POPUP,
            0,
            0,
            0,
            0,
            HWND.Null,
            default,
            default,
            null);
    }

    public unsafe nint Handle => (nint)_hwnd.Value;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (!_hwnd.IsNull)
        {
            PInvoke.DestroyWindow(_hwnd);
            _hwnd = HWND.Null;
        }
    }
}
