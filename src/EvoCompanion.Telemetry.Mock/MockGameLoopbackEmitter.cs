using EvoCompanion.Core.Actions;

namespace EvoCompanion.Telemetry.Mock;

public sealed class MockGameLoopbackEmitter : IOutputEmitter
{
    private readonly Action<MockGameCommand> _applyCommand;
    private readonly Dictionary<(ushort ScanCode, bool Extended), MockGameCommand> _keyMap = new();
    private readonly Dictionary<(uint Device, uint Button), MockGameCommand> _vjoyMap = new();

    public MockGameLoopbackEmitter(Action<MockGameCommand> applyCommand)
    {
        _applyCommand = applyCommand ?? throw new ArgumentNullException(nameof(applyCommand));
    }

    public bool IsAvailable { get; set; } = true;
    public List<MockGameCommand> AppliedCommands { get; } = [];

    public void BindKey(ushort scanCode, bool extended, MockGameCommand command)
    {
        _keyMap[(scanCode, extended)] = command;
    }

    public void BindVJoyButton(uint device, uint button, MockGameCommand command)
    {
        _vjoyMap[(device, button)] = command;
    }

    public void KeyDown(ushort scanCode, bool extended)
    {
        if (_keyMap.TryGetValue((scanCode, extended), out var cmd))
        {
            AppliedCommands.Add(cmd);
            _applyCommand(cmd);
        }
    }

    public void KeyUp(ushort scanCode, bool extended)
    {
    }

    public void SetVJoyButton(uint device, uint button, bool pressed)
    {
        if (!_vjoyMap.TryGetValue((device, button), out var cmd))
        {
            return;
        }

        if (pressed)
        {
            AppliedCommands.Add(cmd);
            _applyCommand(cmd);
        }
        else if (cmd.Kind == MockGameCommandKind.Slot)
        {
            var neutral = new MockGameCommand(MockGameCommandKind.Slot, 0);
            AppliedCommands.Add(neutral);
            _applyCommand(neutral);
        }
    }

    public void SetVJoyAxis(uint device, int axis, float value)
    {
    }

    public void ReleaseAll()
    {
    }

    public void Dispose()
    {
    }
}
