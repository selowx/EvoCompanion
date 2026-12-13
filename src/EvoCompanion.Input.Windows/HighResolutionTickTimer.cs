using EvoCompanion.Core.Timing;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;

namespace EvoCompanion.Input.Windows;

public sealed class HighResolutionTickTimer : ITickTimer
{
    private const uint WaitObject0 = 0x00000000;

    private SafeFileHandle? _timerHandle;
    private bool _usingTimePeriodFallback;
    private bool _disposed;

    public HighResolutionTickTimer()
    {
        var handle = PInvoke.CreateWaitableTimerEx(
            null,
            null,
            PInvoke.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION,
            (uint)SYNCHRONIZATION_ACCESS_RIGHTS.TIMER_ALL_ACCESS);

        if (handle is not null && !handle.IsInvalid)
        {
            _timerHandle = handle;
        }
        else
        {
            handle?.Dispose();
            if (PInvoke.timeBeginPeriod(1) == 0)
            {
                _usingTimePeriodFallback = true;
            }
        }
    }

    public bool IsHighResolution => _timerHandle is not null;

    public unsafe bool WaitNext(TimeSpan interval, CancellationToken ct)
    {
        if (_disposed || ct.IsCancellationRequested)
        {
            return false;
        }

        if (_timerHandle is { IsInvalid: false } handle)
        {
            var ticks100Ns = Math.Max(1L, interval.Ticks);
            var dueTime = -ticks100Ns; // negative = relative time in 100 ns units
            if (PInvoke.SetWaitableTimer(handle, in dueTime, 0, null, null, false))
            {
                var waitResult = PInvoke.WaitForSingleObject(handle, 5000);
                return !ct.IsCancellationRequested && waitResult == (WAIT_EVENT)WaitObject0;
            }
        }

        var ms = Math.Max(1, (int)Math.Round(interval.TotalMilliseconds));
        return !ct.WaitHandle.WaitOne(ms) && !ct.IsCancellationRequested;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timerHandle?.Dispose();
        _timerHandle = null;

        if (_usingTimePeriodFallback)
        {
            PInvoke.timeEndPeriod(1);
            _usingTimePeriodFallback = false;
        }
    }
}
