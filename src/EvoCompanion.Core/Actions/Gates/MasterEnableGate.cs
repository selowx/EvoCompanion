namespace EvoCompanion.Core.Actions.Gates;

public sealed class MasterEnableGate : IActionGate
{
    private volatile bool _enabled;

    public MasterEnableGate(bool enabled = true)
    {
        _enabled = enabled;
    }

    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public bool Allows(OutputBinding binding, out string reason)
    {
        if (_enabled)
        {
            reason = string.Empty;
            return true;
        }

        reason = "MasterDisabled";
        return false;
    }
}
