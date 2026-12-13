namespace EvoCompanion.Core.Input;

public interface IInputState
{
    bool IsHeld(string id);
    float? Axis(string id);
}
