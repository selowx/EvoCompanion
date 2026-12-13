using System.Windows;
using System.Windows.Interop;
using EvoCompanion.Core.Telemetry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace EvoCompanion.App.Overlay;

public static class ClickThroughHelper
{
    public const long WsExLayered = (long)WINDOW_EX_STYLE.WS_EX_LAYERED;
    public const long WsExTransparent = (long)WINDOW_EX_STYLE.WS_EX_TRANSPARENT;
    public const long WsExNoActivate = (long)WINDOW_EX_STYLE.WS_EX_NOACTIVATE;
    public const long WsExToolWindow = (long)WINDOW_EX_STYLE.WS_EX_TOOLWINDOW;

    public static long ComputeExtendedStyle(long currentExStyle, bool editLayout)
    {
        var baseFlags = currentExStyle | WsExLayered | WsExNoActivate | WsExToolWindow;
        return editLayout
            ? baseFlags & ~WsExTransparent
            : baseFlags | WsExTransparent;
    }

    public static bool CanEnterEditLayout(GameStatus status) => status != GameStatus.Live;

    public static void Apply(Window window, bool editLayout)
    {
        ArgumentNullException.ThrowIfNull(window);
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var handle = new HWND(hwnd);
        var current = PInvoke.GetWindowLong(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        var next = unchecked((int)ComputeExtendedStyle(current, editLayout));
        PInvoke.SetWindowLong(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, next);
    }
}
