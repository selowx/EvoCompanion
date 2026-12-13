using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Telemetry.AcEvo.Interop;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Telemetry.AcEvo;

public sealed class SharedMemoryReader : IDisposable
{
    private const int MaxTornReadRetries = 3;

    private readonly AcEvoAdapterOptions _options;
    private readonly ILogger? _logger;

    private MemoryMappedFile? _physicsMap;
    private MemoryMappedViewAccessor? _physicsView;
    private MemoryMappedFile? _graphicsMap;
    private MemoryMappedViewAccessor? _graphicsView;
    private MemoryMappedFile? _staticMap;
    private MemoryMappedViewAccessor? _staticView;

    private bool _loggedNotReady;

    public SharedMemoryReader(AcEvoAdapterOptions options, ILogger? logger = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger;
    }

    public TelemetrySourceState State { get; private set; } = TelemetrySourceState.Waiting;
    public string? FaultReason { get; private set; }
    public bool IsConnected => State == TelemetrySourceState.Connected;

    public long PhysicsCapacity => _physicsView?.Capacity ?? 0;
    public long GraphicsCapacity => _graphicsView?.Capacity ?? 0;
    public long StaticCapacity => _staticView?.Capacity ?? 0;

    /// <summary>
    /// Attempts to open all three AC EVO shared memory segments strictly read-only.
    /// Must only be called after GameProcessWatcher reports the game process is running (S1/S2).
    /// </summary>
    public bool TryOpen()
    {
        if (State == TelemetrySourceState.Connected)
        {
            return true;
        }

        if (State == TelemetrySourceState.Faulted)
        {
            return false;
        }

        try
        {
            if (!TryOpenSegment(_options.PhysicsMapName, Unsafe.SizeOf<AcEvoPhysics>(), ref _physicsMap, ref _physicsView) ||
                !TryOpenSegment(_options.GraphicsMapName, Unsafe.SizeOf<AcEvoGraphics>(), ref _graphicsMap, ref _graphicsView) ||
                !TryOpenSegment(_options.StaticMapName, Unsafe.SizeOf<AcEvoStatic>(), ref _staticMap, ref _staticView))
            {
                return false;
            }

            State = TelemetrySourceState.Connected;
            FaultReason = null;
            _loggedNotReady = false;
            _logger?.LogInformation(
                "Connected to AC EVO shared memory (physics={P}B, graphics={G}B, static={S}B).",
                PhysicsCapacity,
                GraphicsCapacity,
                StaticCapacity);
            return true;
        }
        catch (FileNotFoundException)
        {
            if (!_loggedNotReady)
            {
                _loggedNotReady = true;
                _logger?.LogDebug("AC EVO shared memory maps not ready yet; will retry.");
            }

            CloseHandles();
            return false;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            _logger?.LogWarning(ex, "Failed to open AC EVO shared memory.");
            CloseHandles();
            return false;
        }
    }

    public bool TryReadPhysics(out AcEvoPhysics physics)
    {
        if (_physicsView is null || State != TelemetrySourceState.Connected)
        {
            physics = default;
            return false;
        }

        for (var attempt = 0; attempt < MaxTornReadRetries; attempt++)
        {
            var idBefore = _physicsView.ReadInt32(0);
            _physicsView.Read(0, out AcEvoPhysics sample);
            var idAfter = _physicsView.ReadInt32(0);

            if (idBefore == idAfter && sample.PacketId == idBefore)
            {
                physics = sample;
                return true;
            }
        }

        physics = default;
        return false;
    }

    public bool TryReadGraphics(out AcEvoGraphics graphics)
    {
        if (_graphicsView is null || State != TelemetrySourceState.Connected)
        {
            graphics = default;
            return false;
        }

        for (var attempt = 0; attempt < MaxTornReadRetries; attempt++)
        {
            var idBefore = _graphicsView.ReadInt32(0);
            _graphicsView.Read(0, out AcEvoGraphics sample);
            var idAfter = _graphicsView.ReadInt32(0);

            if (idBefore == idAfter && sample.PacketId == idBefore)
            {
                graphics = sample;
                return true;
            }
        }

        graphics = default;
        return false;
    }

    public bool TryReadStatic(out AcEvoStatic staticData)
    {
        if (_staticView is null || State != TelemetrySourceState.Connected)
        {
            staticData = default;
            return false;
        }

        _staticView.Read(0, out staticData);
        return true;
    }

    public void Close()
    {
        CloseHandles();
        State = TelemetrySourceState.Waiting;
        FaultReason = null;
        _loggedNotReady = false;
    }

    public void Dispose()
    {
        Close();
    }

    private bool TryOpenSegment(
        string mapName,
        int requiredSize,
        ref MemoryMappedFile? map,
        ref MemoryMappedViewAccessor? view)
    {
        if (view is not null)
        {
            return true;
        }

        // S1: Strictly read-only OpenExisting; never creates maps.
        var mmf = MemoryMappedFile.OpenExisting(mapName, MemoryMappedFileRights.Read);
        var accessor = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);

        if (accessor.Capacity < requiredSize)
        {
            var cap = accessor.Capacity;
            accessor.Dispose();
            mmf.Dispose();
            CloseHandles();

            State = TelemetrySourceState.Faulted;
            FaultReason = $"layout mismatch: map '{mapName}' capacity {cap} < required {requiredSize}";
            _logger?.LogError("AC EVO shared memory fault: {Reason}", FaultReason);
            return false;
        }

        map = mmf;
        view = accessor;
        return true;
    }

    private void CloseHandles()
    {
        _physicsView?.Dispose();
        _physicsView = null;
        _physicsMap?.Dispose();
        _physicsMap = null;

        _graphicsView?.Dispose();
        _graphicsView = null;
        _graphicsMap?.Dispose();
        _graphicsMap = null;

        _staticView?.Dispose();
        _staticView = null;
        _staticMap?.Dispose();
        _staticMap = null;
    }
}
