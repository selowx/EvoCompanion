namespace EvoCompanion.Core.Actions;

public interface IActionGate
{
    bool Allows(OutputBinding binding, out string reason);
}
