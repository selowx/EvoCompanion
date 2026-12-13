using EvoCompanion.Core.Actions;
using Windows.Win32;

namespace EvoCompanion.Input.Windows.Output;

public sealed class Win32ForegroundProbe : IForegroundProbe
{
    private readonly Func<IReadOnlyList<int>> _gamePidProvider;

    public Win32ForegroundProbe(Func<IReadOnlyList<int>> gamePidProvider)
    {
        _gamePidProvider = gamePidProvider ?? throw new ArgumentNullException(nameof(gamePidProvider));
    }

    public unsafe bool IsGameForeground
    {
        get
        {
            var pids = _gamePidProvider();
            if (pids.Count == 0)
            {
                return false;
            }

            var hwnd = PInvoke.GetForegroundWindow();
            if (hwnd.IsNull)
            {
                return false;
            }

            uint fgPid = 0;
            PInvoke.GetWindowThreadProcessId(hwnd, &fgPid);
            if (fgPid == 0)
            {
                return false;
            }

            for (var i = 0; i < pids.Count; i++)
            {
                if (pids[i] == (int)fgPid)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
