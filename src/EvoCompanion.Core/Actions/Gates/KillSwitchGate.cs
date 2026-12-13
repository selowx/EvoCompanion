namespace EvoCompanion.Core.Actions.Gates;

public sealed class KillSwitchGate : IActionGate
{
    private volatile bool _engaged;

    public bool Engaged => _engaged;

    public event Action<bool>? StateChanged;

    public void Engage()
    {
        if (!_engaged)
        {
            _engaged = true;
            StateChanged?.Invoke(true);
        }
    }

    public void Disengage()
    {
        if (_engaged)
        {
            _engaged = false;
            StateChanged?.Invoke(false);
        }
    }

    public void Toggle()
    {
        if (_engaged)
        {
            Disengage();
        }
        else
        {
            Engage();
        }
    }

    public bool Allows(OutputBinding binding, out string reason)
    {
        if (!_engaged)
        {
            reason = string.Empty;
            return true;
        }

        reason = "KillSwitch";
        return false;
    }
}
