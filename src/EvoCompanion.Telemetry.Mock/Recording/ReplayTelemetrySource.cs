using System.Text.Json;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock.Recording;

public sealed class ReplayTelemetrySource : ITelemetrySource
{
    private readonly string _filePath;
    private readonly double _speedFactor;

    public ReplayTelemetrySource(string filePath, double speedFactor = 1.0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (speedFactor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(speedFactor));
        }

        _filePath = filePath;
        _speedFactor = speedFactor;
    }

    public string Name => $"Replay ({Path.GetFileName(_filePath)})";
    public TelemetrySourceState State { get; private set; } = TelemetrySourceState.Waiting;
    public event Action<SessionInfo>? SessionChanged;

    public static (SessionInfo Session, List<TelemetryFrame> Frames) LoadTrace(string filePath)
    {
        using var reader = new StreamReader(filePath);
        var firstLine = reader.ReadLine()
            ?? throw new InvalidDataException($"Trace file '{filePath}' is empty.");

        var header = JsonSerializer.Deserialize<TelemetryTraceHeader>(firstLine, TelemetryRecorder.LineOptions)
            ?? throw new InvalidDataException($"Invalid trace header in '{filePath}'.");

        var frames = new List<TelemetryFrame>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var frame = JsonSerializer.Deserialize<TelemetryFrame>(line, TelemetryRecorder.LineOptions);
            if (frame is not null)
            {
                frames.Add(frame);
            }
        }

        return (header.Session, frames);
    }

    public void ReplayAllFast(TelemetryHub hub, Action<TelemetryFrame>? onFrame = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        var (session, frames) = LoadTrace(_filePath);
        State = TelemetrySourceState.Connected;
        hub.PublishSession(session);
        SessionChanged?.Invoke(session);

        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            var hr = new HighRateSample(
                frame.Timestamp,
                frame.Sequence,
                frame.FinalFf,
                frame.LatG,
                frame.LongG,
                frame.VertG,
                frame.SpeedKmh,
                frame.Brake);
            hub.PushHighRate(in hr);
            hub.Publish(frame);
            onFrame?.Invoke(frame);
        }
    }

    public async Task StartAsync(TelemetryHub hub, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(hub);
        var (session, frames) = LoadTrace(_filePath);
        State = TelemetrySourceState.Connected;
        hub.PublishSession(session);
        SessionChanged?.Invoke(session);

        double? prevTs = null;
        try
        {
            for (var i = 0; i < frames.Count && !ct.IsCancellationRequested; i++)
            {
                var frame = frames[i];
                if (prevTs is { } prev)
                {
                    var waitSec = (frame.Timestamp - prev) / _speedFactor;
                    if (waitSec > 0.001)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(waitSec), ct).ConfigureAwait(false);
                    }
                }

                prevTs = frame.Timestamp;
                var hr = new HighRateSample(
                    frame.Timestamp,
                    frame.Sequence,
                    frame.FinalFf,
                    frame.LatG,
                    frame.LongG,
                    frame.VertG,
                    frame.SpeedKmh,
                    frame.Brake);
                hub.PushHighRate(in hr);
                hub.Publish(frame);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    public ValueTask DisposeAsync()
    {
        State = TelemetrySourceState.Waiting;
        return ValueTask.CompletedTask;
    }
}
