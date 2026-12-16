using System.IO;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Timing;
using EvoCompanion.Input.Windows;
using EvoCompanion.Telemetry.AcEvo;
using EvoCompanion.Telemetry.Mock;
using EvoCompanion.Telemetry.Mock.Recording;
using EvoCompanion.Telemetry.Mock.Scenarios;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.App.Services;

public sealed class TelemetryService : IDisposable
{
    private readonly TelemetryHub _hub;
    private readonly IClock _clock;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<TelemetryService> _logger;
    private readonly object _sync = new();

    private GameProcessWatcher? _processWatcher;
    private ITelemetrySource? _activeSource;
    private CancellationTokenSource? _cts;
    private Task? _runTask;

    public TelemetryService(TelemetryHub hub, IClock clock, ILoggerFactory loggerFactory)
    {
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = loggerFactory.CreateLogger<TelemetryService>();
    }

    public TelemetryHub Hub => _hub;
    public TelemetrySourceState State => _activeSource?.State ?? TelemetrySourceState.Waiting;
    public string SourceName => _activeSource?.Name ?? "Stopped";

    public IReadOnlyList<int> GetGameProcessIds()
    {
        lock (_sync)
        {
            return _processWatcher?.ActiveProcessIds ?? Array.Empty<int>();
        }
    }

    public void Start(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Stop();

        lock (_sync)
        {
            _processWatcher = new GameProcessWatcher(settings.GameExeNames);
            _processWatcher.Start();

            ITelemetrySource source;
            switch (settings.TelemetrySource)
            {
                case TelemetrySourceKind.Mock:
                    source = new MockTelemetrySource(ScenarioCatalog.Create(settings.MockScenario), clock: _clock);
                    break;
                case TelemetrySourceKind.Replay when !string.IsNullOrWhiteSpace(settings.ReplayPath) && File.Exists(settings.ReplayPath):
                    source = new ReplayTelemetrySource(settings.ReplayPath);
                    break;
                default:
                    var adapterOpts = new AcEvoAdapterOptions { GameExeNames = settings.GameExeNames };
                    source = new AcEvoTelemetrySource(
                        adapterOpts,
                        _processWatcher,
                        new HighResolutionTickTimer(),
                        _loggerFactory.CreateLogger<AcEvoTelemetrySource>(),
                        _clock);
                    break;
            }

            _activeSource = source;
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            _runTask = Task.Run(() => source.StartAsync(_hub, ct), ct);
            _logger.LogInformation("TelemetryService started with source '{Source}'.", source.Name);
        }
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        Task? runTask;
        ITelemetrySource? source;
        GameProcessWatcher? watcher;

        lock (_sync)
        {
            cts = _cts;
            runTask = _runTask;
            source = _activeSource;
            watcher = _processWatcher;
            _cts = null;
            _runTask = null;
            _activeSource = null;
            _processWatcher = null;
        }

        if (cts is not null)
        {
            cts.Cancel();
            try
            {
                runTask?.Wait(TimeSpan.FromSeconds(2));
            }
            catch
            {
                // Ignore cancellation exceptions on stop
            }

            cts.Dispose();
        }

        if (source is not null)
        {
            try
            {
                source.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
            }
            catch
            {
                // Ignore dispose errors
            }
        }

        watcher?.Dispose();
    }

    public void Dispose()
    {
        Stop();
    }
}
