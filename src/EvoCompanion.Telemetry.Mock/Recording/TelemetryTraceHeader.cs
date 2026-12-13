using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock.Recording;

public sealed record TelemetryTraceHeader(int SchemaVersion, SessionInfo Session);
