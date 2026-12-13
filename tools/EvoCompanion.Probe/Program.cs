using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Telemetry.AcEvo;
using EvoCompanion.Telemetry.Mock.Recording;

namespace EvoCompanion.Probe;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        string? recordPath = null;
        var inputsMode = false;
        string? testOutputKind = null;
        string? testOutputBinding = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--record" && i + 1 < args.Length)
            {
                recordPath = args[++i];
            }
            else if (args[i] == "--inputs")
            {
                inputsMode = true;
            }
            else if (args[i] == "--test-output" && i + 2 < args.Length)
            {
                testOutputKind = args[++i];
                testOutputBinding = args[++i];
            }
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        if (inputsMode)
        {
            return InputMode.Run(cts.Token);
        }

        if (testOutputKind is not null && testOutputBinding is not null)
        {
            return OutputTestMode.Run(testOutputKind, testOutputBinding, cts.Token);
        }

        var options = new AcEvoAdapterOptions();
        var hub = new TelemetryHub();
        await using var source = new AcEvoTelemetrySource(options);

        using var recorder = !string.IsNullOrWhiteSpace(recordPath)
            ? new TelemetryRecorder(recordPath)
            : null;
        var headerWritten = false;

        var runTask = source.StartAsync(hub, cts.Token);

        long prevSeq = 0;
        var prevTime = Environment.TickCount64;
        var pktHz = 0.0;

        Console.WriteLine("EvoCompanion.Probe starting (read-only shared memory)...");

        try
        {
            while (!cts.IsCancellationRequested)
            {
                await Task.Delay(100, cts.Token).ConfigureAwait(false);
                var frame = hub.Latest;
                var session = hub.CurrentSession;

                var nowMs = Environment.TickCount64;
                var dtSec = (nowMs - prevTime) / 1000.0;
                if (dtSec >= 0.5)
                {
                    var dSeq = Math.Max(0, frame.Sequence - prevSeq);
                    pktHz = dSeq / dtSec;
                    prevSeq = frame.Sequence;
                    prevTime = nowMs;
                }

                if (recorder is not null && frame.IsFresh)
                {
                    if (!headerWritten && session is not null)
                    {
                        recorder.WriteHeader(session);
                        headerWritten = true;
                    }

                    recorder.WriteFrame(frame);
                }

                if (!Console.IsOutputRedirected)
                {
                    Console.SetCursorPosition(0, 0);
                }

                Console.WriteLine(LiveTable.Format(
                    source.State,
                    source.ProcessWatcher.IsRunning,
                    source.FaultReason,
                    session,
                    frame,
                    pktHz));
            }
        }
        catch (OperationCanceledException)
        {
            // Normal exit
        }

        await runTask.ConfigureAwait(false);
        return 0;
    }
}
