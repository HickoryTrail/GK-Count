using System.Runtime.InteropServices;

namespace GKCount;

internal static partial class AppIdentity
{
    public static readonly string PackageFamily = GetFamily();
    public static string MutexPrefix => @"Local\GKCount." + PackageFamily;
    public static string WindowClass => "GKCount.Host." + PackageFamily;

    private static unsafe string GetFamily()
    {
        uint length = 0;
        if (GetCurrentPackageFamilyName(&length, null) != 122)
            return "Desktop";
        char* buffer = stackalloc char[(int)length];
        return GetCurrentPackageFamilyName(&length, buffer) == 0 ? new string(buffer) : "Desktop";
    }

    [LibraryImport("kernel32.dll")]
    private static unsafe partial int GetCurrentPackageFamilyName(uint* length, char* family);
}
