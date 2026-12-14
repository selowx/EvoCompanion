using System.Windows;
using System.Windows.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;

namespace EvoCompanion.App.Overlay;

public static class WindowThemeHelper
{
    public static unsafe void EnableDarkTitleBar(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        try
        {
            int useDark = 1;
            PInvoke.DwmSetWindowAttribute(
                new HWND(hwnd),
                DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE,
                &useDark,
                sizeof(int));
        }
        catch
        {
            // Ignore on older Windows builds that do not support DWMWA_USE_IMMERSIVE_DARK_MODE.
        }
    }
}
