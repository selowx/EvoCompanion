using System.Runtime.InteropServices;

namespace EvoCompanion.Input.Windows.Output;

internal static partial class VJoyNative
{
    public const int VjdStatOwn = 0;
    public const int VjdStatFree = 1;

    public const uint HidUsageX = 0x30;
    public const uint HidUsageY = 0x31;
    public const uint HidUsageZ = 0x32;
    public const uint HidUsageRx = 0x33;
    public const uint HidUsageRy = 0x34;
    public const uint HidUsageRz = 0x35;
    public const uint HidUsageSl0 = 0x36;
    public const uint HidUsageSl1 = 0x37;

    [LibraryImport("vJoyInterface.dll", EntryPoint = "vJoyEnabled")]
    public static partial int VJoyEnabled();

    [LibraryImport("vJoyInterface.dll", EntryPoint = "GetVJDStatus")]
    public static partial int GetVJDStatus(uint rID);

    [LibraryImport("vJoyInterface.dll", EntryPoint = "AcquireVJD")]
    public static partial int AcquireVJD(uint rID);

    [LibraryImport("vJoyInterface.dll", EntryPoint = "RelinquishVJD")]
    public static partial void RelinquishVJD(uint rID);

    [LibraryImport("vJoyInterface.dll", EntryPoint = "SetBtn")]
    public static partial int SetBtn(int value, uint rID, byte nBtn);

    [LibraryImport("vJoyInterface.dll", EntryPoint = "SetAxis")]
    public static partial int SetAxis(int value, uint rID, uint axis);

    [LibraryImport("vJoyInterface.dll", EntryPoint = "ResetVJD")]
    public static partial int ResetVJD(uint rID);

    [LibraryImport("vJoyInterface.dll", EntryPoint = "GetVJDButtonNumber")]
    public static partial int GetVJDButtonNumber(uint rID);

    [LibraryImport("vJoyInterface.dll", EntryPoint = "GetVJDAxisExist")]
    public static partial int GetVJDAxisExist(uint rID, uint axis);
}
