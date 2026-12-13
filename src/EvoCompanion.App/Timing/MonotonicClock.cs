using System.Diagnostics;
using EvoCompanion.Core.Timing;

namespace EvoCompanion.App.Timing;

public sealed class MonotonicClock : IClock
{
    private readonly long _startTimestamp = Stopwatch.GetTimestamp();

    public double Now => Stopwatch.GetElapsedTime(_startTimestamp).TotalSeconds;
}
