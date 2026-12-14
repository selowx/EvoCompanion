using EvoCompanion.Core.Actions;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Input.Windows.Output;

public sealed class VJoyEmitter : IOutputEmitter
{
    private const int AxisMin = 0x1;
    private const int AxisMid = 0x4000;
    private const int AxisMax = 0x8000;

    private readonly ILogger? _logger;
    private readonly object _sync = new();
    private readonly HashSet<uint> _acquiredDevices = [];
    private readonly HashSet<(uint Device, uint Button)> _heldButtons = [];
    private readonly HashSet<(uint Device, uint AxisUsage)> _touchedAxes = [];

    private bool _initialized;
    private bool _available;
    private bool _disposed;

    public VJoyEmitter(ILogger? logger = null)
    {
        _logger = logger;
    }

    public bool IsAvailable
    {
        get
        {
            lock (_sync)
            {
                EnsureInitializedLocked();
                return _available && !_disposed;
            }
        }
    }

    public void KeyDown(ushort scanCode, bool extended)
    {
    }

    public void KeyUp(ushort scanCode, bool extended)
    {
    }

    public void SetVJoyButton(uint device, uint button, bool pressed)
    {
        if (device == 0 || button == 0 || button > 128)
        {
            return;
        }

        lock (_sync)
        {
            if (_disposed || !EnsureDeviceAcquiredLocked(device))
            {
                return;
            }

            if (pressed)
            {
                _heldButtons.Add((device, button));
            }
            else
            {
                _heldButtons.Remove((device, button));
            }

            try
            {
                VJoyNative.SetBtn(pressed ? 1 : 0, device, (byte)button);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "vJoy SetBtn failed for device {Device} button {Button}.", device, button);
            }
        }
    }

    public void SetVJoyAxis(uint device, int axis, float value)
    {
        if (device == 0)
        {
            return;
        }

        var usage = MapAxisUsage(axis);
        var clamped = Math.Clamp(value, 0f, 1f);
        var raw = AxisMin + (int)MathF.Round(clamped * (AxisMax - AxisMin));

        lock (_sync)
        {
            if (_disposed || !EnsureDeviceAcquiredLocked(device))
            {
                return;
            }

            _touchedAxes.Add((device, usage));
            try
            {
                VJoyNative.SetAxis(raw, device, usage);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "vJoy SetAxis failed for device {Device} axis {Axis}.", device, axis);
            }
        }
    }

    public void ReleaseAll()
    {
        lock (_sync)
        {
            if (!_available)
            {
                _heldButtons.Clear();
                _touchedAxes.Clear();
                return;
            }

            foreach (var (device, button) in _heldButtons)
            {
                try
                {
                    VJoyNative.SetBtn(0, device, (byte)button);
                }
                catch
                {
                    // Best-effort fail-safe release
                }
            }

            _heldButtons.Clear();

            foreach (var (device, usage) in _touchedAxes)
            {
                try
                {
                    // SetVJoyAxis maps [0..1] to [AxisMin..AxisMax], so neutral/released pedal axis is AxisMin (0%)
                    VJoyNative.SetAxis(AxisMin, device, usage);
                }
                catch
                {
                    // Best-effort fail-safe release
                }
            }

            _touchedAxes.Clear();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            ReleaseAll();
            foreach (var dev in _acquiredDevices)
            {
                try
                {
                    VJoyNative.ResetVJD(dev);
                    VJoyNative.RelinquishVJD(dev);
                }
                catch
                {
                    // Ignore shutdown failures
                }
            }

            _acquiredDevices.Clear();
            _disposed = true;
        }
    }

    private void EnsureInitializedLocked()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        try
        {
            _available = VJoyNative.VJoyEnabled() != 0;
            if (!_available)
            {
                _logger?.LogInformation("vJoy driver is installed but disabled; vJoy outputs unavailable.");
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            _available = false;
            _logger?.LogInformation("vJoyInterface.dll not found or incompatible; vJoy outputs unavailable.");
        }
    }

    private bool EnsureDeviceAcquiredLocked(uint device)
    {
        EnsureInitializedLocked();
        if (!_available)
        {
            return false;
        }

        if (_acquiredDevices.Contains(device))
        {
            return true;
        }

        try
        {
            var status = VJoyNative.GetVJDStatus(device);
            if (status == VJoyNative.VjdStatOwn)
            {
                _acquiredDevices.Add(device);
                return true;
            }

            if (status == VJoyNative.VjdStatFree && VJoyNative.AcquireVJD(device) != 0)
            {
                VJoyNative.ResetVJD(device);
                _acquiredDevices.Add(device);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to acquire vJoy device {Device}.", device);
        }

        return false;
    }

    private static uint MapAxisUsage(int axis) => axis switch
    {
        0 => VJoyNative.HidUsageX,
        1 => VJoyNative.HidUsageY,
        2 => VJoyNative.HidUsageZ,
        3 => VJoyNative.HidUsageRx,
        4 => VJoyNative.HidUsageRy,
        5 => VJoyNative.HidUsageRz,
        6 => VJoyNative.HidUsageSl0,
        7 => VJoyNative.HidUsageSl1,
        >= 0x30 and <= 0x37 => (uint)axis,
        _ => VJoyNative.HidUsageX
    };
}
