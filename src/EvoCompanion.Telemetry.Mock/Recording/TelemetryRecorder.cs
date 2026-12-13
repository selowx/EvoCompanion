using System.Text.Json;
using System.Text.Json.Serialization;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock.Recording;

public sealed class TelemetryRecorder : IDisposable
{
    public static readonly JsonSerializerOptions LineOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly StreamWriter _writer;
    private bool _headerWritten;
    private bool _disposed;

    public TelemetryRecorder(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _writer = new StreamWriter(File.Create(filePath));
    }

    public void WriteHeader(SessionInfo session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_headerWritten)
        {
            return;
        }

        var header = new TelemetryTraceHeader(1, session);
        _writer.WriteLine(JsonSerializer.Serialize(header, LineOptions));
        _headerWritten = true;
    }

    public void WriteFrame(TelemetryFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!_headerWritten)
        {
            WriteHeader(new SessionInfo("unknown", "Unknown", "unknown", frame.MaxRpm, null, null));
        }

        _writer.WriteLine(JsonSerializer.Serialize(frame, LineOptions));
    }

    public void Flush()
    {
        if (!_disposed)
        {
            _writer.Flush();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _writer.Flush();
        _writer.Dispose();
    }
}
