namespace EvoCompanion.Input.Windows.DirectInput;

public sealed record DeviceInfo(
    Guid InstanceGuid,
    string ProductName,
    int ButtonCount,
    int AxisCount,
    int PovCount);
