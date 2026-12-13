using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Ffb.Logic;

public interface IFfbHelper
{
    string Name { get; }
    void OnSample(in HighRateSample sample);
    void OnTick(in TickContext tick);
    object Snapshot();
    void Reset();
}
