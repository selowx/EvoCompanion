using Vortice.DirectInput;

namespace EvoCompanion.Input.Windows.DirectInput;

public static class DeviceCatalog
{
    public static bool IsExcludedDevice(string? productName)
    {
        return !string.IsNullOrWhiteSpace(productName) &&
            productName.Contains("vJoy", StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<DeviceInfo> EnumerateDevices()
    {
        var results = new List<DeviceInfo>();
        using var directInput = DInput.DirectInput8Create();
        var instances = directInput.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly);

        foreach (var inst in instances)
        {
            if (IsExcludedDevice(inst.ProductName))
            {
                continue;
            }

            var buttons = 0;
            var axes = 0;
            var povs = 0;

            try
            {
                using var dev = directInput.CreateDevice(inst.InstanceGuid);
                var caps = dev.Capabilities;
                buttons = caps.ButtonCount;
                axes = caps.AxeCount;
                povs = caps.PovCount;
            }
            catch
            {
                // Device may have disconnected during enumeration
            }

            results.Add(new DeviceInfo(
                inst.InstanceGuid,
                inst.ProductName ?? string.Empty,
                buttons,
                axes,
                povs));
        }

        return results;
    }
}
