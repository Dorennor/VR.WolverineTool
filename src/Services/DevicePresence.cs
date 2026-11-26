using System.Runtime.InteropServices;

namespace WolverineTool.Services;

public enum Presence
{
    /// <summary>No cable / dongle: Windows doesn't see the controller at all.</summary>
    Absent,
    /// <summary>Cable / dongle connected, but the controller doesn't answer (turned off or still waking up).</summary>
    Off,
    /// <summary>The controller answers (Windows created its Xbox game-controller child device).</summary>
    On,
}

/// <summary>
/// What Windows (Plug and Play) knows about the controller — independent of Razer's library, which
/// only sees the controller while the app is in front (foreground rule).
/// The V3 Pro is USB VID 0x1532 / PID 0x0A3F on the cable and through the HyperSpeed dongle. The cable
/// powers it, so the USB device exists even when the controller is off; only when the controller
/// really answers does Windows add a child "USB\VID_045E&amp;PID_02FF&amp;IG_00\…" (Xbox game controller).
/// Verified on cable 2026-11-26 (off / lit but not fully on → no child; fully on → child).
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

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNode(out uint devInst, string deviceId, int flags);

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_Child(out uint child, uint devInst, int flags);

    /// <summary>Null if the query failed (then don't guess).</summary>
    public static (Presence State, List<string> Ids)? Check()
    {
        try
        {
            const int flags = CM_GETIDLIST_FILTER_ENUMERATOR | CM_GETIDLIST_FILTER_PRESENT;
            if (CM_Get_Device_ID_List_Size(out var len, "USB", flags) != 0 || len <= 0) return null;
            var buf = new char[len];
            if (CM_Get_Device_ID_List("USB", buf, len, flags) != 0) return null;
            var ids = new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Where(id => id.Contains(Match, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (ids.Count == 0) return (Presence.Absent, ids);
            foreach (var id in ids)
                if (CM_Locate_DevNode(out var dev, id, 0) == 0 && CM_Get_Child(out _, dev, 0) == 0)
                    return (Presence.On, ids);
            return (Presence.Off, ids);
        }
        catch { return null; }
    }
}
