using System.Diagnostics;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Timing;
using Microsoft.Extensions.Logging;
using Vortice.DirectInput;

namespace EvoCompanion.Input.Windows.DirectInput;

public sealed class DirectInputListener : IRawInputSource
{
    private const float AxisChangeThreshold = 0.002f;
    private const double ReEnumerateIntervalSeconds = 3.0;
    private const int DisconnectFailureThreshold = 5;

    private readonly IWindowHandleProvider _hwndProvider;
    private readonly ITickTimer? _timer;
    private readonly IClock? _clock;
    private readonly double _pollHz;
    private readonly ILogger? _logger;

    private CancellationTokenSource? _cts;
    private Thread? _thread;
    private bool _disposed;

    public DirectInputListener(
        IWindowHandleProvider hwndProvider,
        ITickTimer? timer = null,
        double pollHz = 500.0,
        ILogger? logger = null,
        IClock? clock = null)
    {
        _hwndProvider = hwndProvider ?? throw new ArgumentNullException(nameof(hwndProvider));
        _timer = timer;
        _clock = clock;
        _pollHz = Math.Clamp(pollHz, 60.0, 1000.0);
        _logger = logger;
    }

    public string Name => "DirectInput";
    public event Action<RawInputEvent>? InputReceived;

    public void Start()
    {
        if (_thread is not null || _disposed)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _thread = new Thread(() => PollLoop(ct))
        {
            IsBackground = true,
            Name = "EvoCompanion.DirectInput"
        };
        _thread.Start();
    }

    public void Stop()
    {
        if (_cts is null)
        {
            return;
        }

        _cts.Cancel();
        _thread?.Join(TimeSpan.FromSeconds(2));
        _thread = null;
        _cts.Dispose();
        _cts = null;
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

    private void PollLoop(CancellationToken ct)
    {
        var startTs = Stopwatch.GetTimestamp();
        var interval = TimeSpan.FromSeconds(1.0 / _pollHz);

        using var directInput = DInput.DirectInput8Create();
        var devices = new List<TrackedDevice>();
        var lastEnumTime = double.NegativeInfinity;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var now = _clock is not null
                    ? _clock.Now
                    : Stopwatch.GetElapsedTime(startTs).TotalSeconds;

                // Periodically scan for hot-plugged USB devices (shifters, button boxes, wheelbases)
                if (double.IsNegativeInfinity(lastEnumTime) || now - lastEnumTime >= ReEnumerateIntervalSeconds)
                {
                    lastEnumTime = now;
                    AttachDevices(directInput, devices);
                }

                for (var i = devices.Count - 1; i >= 0; i--)
                {
                    var tracked = devices[i];
                    if (PollDevice(tracked, now))
                    {
                        tracked.ConsecutiveFailures = 0;
                    }
                    else
                    {
                        tracked.ConsecutiveFailures++;
                        if (tracked.ConsecutiveFailures >= DisconnectFailureThreshold)
                        {
                            _logger?.LogInformation("DirectInput device disconnected: {Name} ({Guid})", tracked.ProductName, tracked.DeviceId);
                            tracked.Dispose();
                            devices.RemoveAt(i);
                        }
                    }
                }

                if (_timer is not null)
                {
                    _timer.WaitNext(interval, ct);
                }
                else
                {
                    var ms = Math.Max(1, (int)Math.Round(interval.TotalMilliseconds));
                    ct.WaitHandle.WaitOne(ms);
                }
            }
        }
        finally
        {
            for (var i = 0; i < devices.Count; i++)
            {
                devices[i].Dispose();
            }

            devices.Clear();
        }
    }

    private void AttachDevices(IDirectInput8 directInput, List<TrackedDevice> devices)
    {
        var existingGuids = new HashSet<Guid>();
        for (var i = 0; i < devices.Count; i++)
        {
            existingGuids.Add(devices[i].InstanceGuid);
        }

        IList<DeviceInstance> instances;
        try
        {
            instances = directInput.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "DirectInput device enumeration failed.");
            return;
        }

        var hwnd = _hwndProvider.Handle;

        foreach (var inst in instances)
        {
            if (DeviceCatalog.IsExcludedDevice(inst.ProductName) || existingGuids.Contains(inst.InstanceGuid))
            {
                continue;
            }

            IDirectInputDevice8? dev = null;
            try
            {
                dev = directInput.CreateDevice(inst.InstanceGuid);
                // S4: Passive background + non-exclusive reading ONLY. Never acquire exclusively or create FFB effects.
                dev.SetCooperativeLevel(hwnd, CooperativeLevel.Background | CooperativeLevel.NonExclusive);
                dev.SetDataFormat<RawJoystickState>();
                dev.Acquire();

                var caps = dev.Capabilities;
                var tracked = new TrackedDevice(
                    inst.InstanceGuid,
                    inst.InstanceGuid.ToString("D"),
                    inst.ProductName ?? string.Empty,
                    dev,
                    Math.Min(caps.ButtonCount, 128),
                    Math.Min(caps.PovCount, 4));
                devices.Add(tracked);
                _logger?.LogInformation("DirectInput listening (passive): {Name} ({Guid})", tracked.ProductName, tracked.DeviceId);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Could not attach DirectInput device '{Name}'.", inst.ProductName);
                dev?.Dispose();
            }
        }
    }

    private bool PollDevice(TrackedDevice tracked, double now)
    {
        JoystickState state;
        try
        {
            tracked.Device.Poll();
            state = tracked.Device.GetCurrentJoystickState();
        }
        catch
        {
            try
            {
                tracked.Device.Acquire();
                tracked.Device.Poll();
                state = tracked.Device.GetCurrentJoystickState();
            }
            catch
            {
                return false;
            }
        }

        var buttons = state.Buttons;
        var povs = state.PointOfViewControllers;
        var sliders = state.Sliders;

        Span<float> axes = stackalloc float[8];
        axes[0] = NormalizeRawAxis(state.X);
        axes[1] = NormalizeRawAxis(state.Y);
        axes[2] = NormalizeRawAxis(state.Z);
        axes[3] = NormalizeRawAxis(state.RotationX);
        axes[4] = NormalizeRawAxis(state.RotationY);
        axes[5] = NormalizeRawAxis(state.RotationZ);
        axes[6] = sliders.Length > 0 ? NormalizeRawAxis(sliders[0]) : 0f;
        axes[7] = sliders.Length > 1 ? NormalizeRawAxis(sliders[1]) : 0f;

        if (!tracked.HasInitialState)
        {
            tracked.HasInitialState = true;
            for (var b = 0; b < tracked.ButtonCount && b < buttons.Length; b++)
            {
                tracked.LastButtons[b] = buttons[b];
            }

            for (var p = 0; p < tracked.PovCount && p < povs.Length; p++)
            {
                tracked.LastPovs[p] = povs[p];
            }

            for (var a = 0; a < 8; a++)
            {
                tracked.LastAxes[a] = axes[a];
            }

            return true;
        }

        for (var b = 0; b < tracked.ButtonCount && b < buttons.Length; b++)
        {
            var cur = buttons[b];
            if (cur != tracked.LastButtons[b])
            {
                tracked.LastButtons[b] = cur;
                InputReceived?.Invoke(new RawInputEvent(
                    RawInputSourceKind.DirectInputButton,
                    tracked.DeviceId,
                    b,
                    cur ? 1f : 0f,
                    now));
            }
        }

        for (var p = 0; p < tracked.PovCount && p < povs.Length; p++)
        {
            var cur = povs[p];
            if (cur != tracked.LastPovs[p])
            {
                tracked.LastPovs[p] = cur;
                InputReceived?.Invoke(new RawInputEvent(
                    RawInputSourceKind.DirectInputPov,
                    tracked.DeviceId,
                    p,
                    cur,
                    now));
            }
        }

        for (var a = 0; a < 8; a++)
        {
            var cur = axes[a];
            if (Math.Abs(cur - tracked.LastAxes[a]) > AxisChangeThreshold)
            {
                tracked.LastAxes[a] = cur;
                InputReceived?.Invoke(new RawInputEvent(
                    RawInputSourceKind.DirectInputAxis,
                    tracked.DeviceId,
                    a,
                    cur,
                    now));
            }
        }

        return true;
    }

    private static float NormalizeRawAxis(int raw)
    {
        return Math.Clamp((raw - 32767.5f) / 32767.5f, -1f, 1f);
    }

    private sealed class TrackedDevice : IDisposable
    {
        public TrackedDevice(
            Guid instanceGuid,
            string deviceId,
            string productName,
            IDirectInputDevice8 device,
            int buttonCount,
            int povCount)
        {
            InstanceGuid = instanceGuid;
            DeviceId = deviceId;
            ProductName = productName;
            Device = device;
            ButtonCount = buttonCount;
            PovCount = povCount;
            LastButtons = new bool[buttonCount];
            LastPovs = new int[povCount];
            LastAxes = new float[8];
        }

        public Guid InstanceGuid { get; }
        public string DeviceId { get; }
        public string ProductName { get; }
        public IDirectInputDevice8 Device { get; }
        public int ButtonCount { get; }
        public int PovCount { get; }
        public bool HasInitialState { get; set; }
        public int ConsecutiveFailures { get; set; }
        public bool[] LastButtons { get; }
        public int[] LastPovs { get; }
        public float[] LastAxes { get; }

        public void Dispose()
        {
            try
            {
                Device.Unacquire();
            }
            catch
            {
                // Ignore
            }

            Device.Dispose();
        }
    }
}
