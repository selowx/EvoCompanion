using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Probe;

public static class LiveTable
{
    public static string Format(
        TelemetrySourceState state,
        bool processRunning,
        string? faultReason,
        SessionInfo? session,
        TelemetryFrame frame,
        double packetHz)
    {
        var rawGear = frame.Gear + 1;
        var car = session is null ? "(none)" : $"{session.CarDisplayName} [{session.CarId}]";
        var track = session?.TrackId ?? "(none)";
        var ind = frame.Indicators?.ToString() ?? "null";
        var steerDeg = frame.SteerDegrees.HasValue ? $"{frame.SteerDegrees.Value,6:F1} deg" : "   n/a   ";

        return
            $"""
            === EvoCompanion Probe (Read-Only) ===
            Process : {(processRunning ? "RUNNING" : "Waiting for AssettoCorsaEVO...")}
            SM State: {state}{(string.IsNullOrEmpty(faultReason) ? "" : $" ({faultReason})")}
            Session : Car={car} | Track={track} | MaxGear={session?.MaxGear?.ToString() ?? "?"}
            Status  : {frame.Status,-10} Fresh={frame.IsFresh,-5} InPit={frame.InPit,-5} PktRate={packetHz,5:F0} Hz (seq={frame.Sequence})
            Drivetr.: Gear={frame.Gear,2} (raw={rawGear}) | RPM={frame.Rpm,6:F0}/{frame.MaxRpm,6:F0} | Speed={frame.SpeedKmh,6:F1} km/h
            Pedals  : Thr={frame.Throttle:F2} Brk={frame.Brake:F2} Clt={frame.Clutch:F2} | ABS={frame.AbsActive} TC={frame.TcActive}
            Steer/G : Norm={frame.SteerNormalized,6:F3} ({steerDeg}) | LatG={frame.LatG,6:F2} LongG={frame.LongG,6:F2} VertG={frame.VertG,6:F2}
            Slip/FFB: Slip=[{frame.WheelSlip.FL:F2},{frame.WheelSlip.FR:F2},{frame.WheelSlip.RL:F2},{frame.WheelSlip.RR:F2}] | FinalFF={frame.FinalFf,6:F3}
            Lights  : Indicators={ind}
            (Press Ctrl+C to stop)
            """;
    }
}
