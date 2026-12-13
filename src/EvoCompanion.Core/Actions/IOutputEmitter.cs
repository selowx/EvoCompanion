namespace EvoCompanion.Core.Actions;

public interface IOutputEmitter : IDisposable
{
    bool IsAvailable { get; }
    void KeyDown(ushort scanCode, bool extended);
    void KeyUp(ushort scanCode, bool extended);
    void SetVJoyButton(uint device, uint button, bool pressed);
    void SetVJoyAxis(uint device, int axis, float value);
    void ReleaseAll();
}
