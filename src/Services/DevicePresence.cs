using System.Runtime.InteropServices;

namespace WolverineTool.Services;

/// <summary>
/// Is the controller present in Windows at all (Plug and Play)? Independent of Razer's library,
/// which only sees the controller while the app is in front (foreground rule). The V3 Pro shows up
/// as USB VID 0x1532 / PID 0x0A3F both on the cable and through the HyperSpeed dongle.
/// </summary>
public static class DevicePresence
{
    private const string Match = "VID_1532&PID_0A3F";
    private const int CM_GETIDLIST_FILTER_ENUMERATOR = 0x1;
    private const int CM_GETIDLIST_FILTER_PRESENT = 0x100;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_List_Size(out int length, string? filter, int flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_List(string? filter, char[] buffer, int length, int flags);

    /// <summary>Instance ids of the present controller devices (empty = Windows doesn't see it). Null if the query failed.</summary>
    public static List<string>? Find()
    {
        try
        {
            const int flags = CM_GETIDLIST_FILTER_ENUMERATOR | CM_GETIDLIST_FILTER_PRESENT;
            if (CM_Get_Device_ID_List_Size(out var len, "USB", flags) != 0 || len <= 0) return null;
            var buf = new char[len];
            if (CM_Get_Device_ID_List("USB", buf, len, flags) != 0) return null;
            return new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Where(id => id.Contains(Match, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        catch { return null; }
    }
}
