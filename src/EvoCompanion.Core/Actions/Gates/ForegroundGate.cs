namespace EvoCompanion.Core.Actions.Gates;

public sealed class ForegroundGate : IActionGate
{
    private readonly IForegroundProbe _probe;

    public ForegroundGate(IForegroundProbe probe)
    {
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
    }

    public bool Allows(OutputBinding binding, out string reason)
    {
        if (binding is not KeyOutput)
        {
            reason = string.Empty;
            return true;
        }

        if (_probe.IsGameForeground)
        {
            reason = string.Empty;
            return true;
        }

        reason = "NotForeground";
        return false;
    }
}
