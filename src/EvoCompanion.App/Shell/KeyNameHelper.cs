using System.Globalization;
using Windows.Win32;

namespace EvoCompanion.App.Shell;

public static class KeyNameHelper
{
    public static unsafe string FormatKey(ushort scanCode, bool extended)
    {
        var name = GetKeyName(scanCode, extended);
        return string.IsNullOrWhiteSpace(name)
            ? $"0x{scanCode:X2}"
            : $"0x{scanCode:X2} ({name})";
    }

    public static unsafe string GetKeyName(ushort scanCode, bool extended)
    {
        var lParam = (scanCode << 16) | (extended ? (1 << 24) : 0);
        Span<char> buffer = stackalloc char[64];
        fixed (char* pBuf = buffer)
        {
            var len = PInvoke.GetKeyNameText(lParam, pBuf, buffer.Length);
            if (len > 0)
            {
                return new string(pBuf, 0, len);
            }
        }

        return string.Create(CultureInfo.InvariantCulture, $"0x{scanCode:X2}");
    }
}
