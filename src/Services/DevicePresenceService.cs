using System.Runtime.InteropServices;

using WolverineTool.Interfaces;
using WolverineTool.Models.Device;
using WolverineTool.Models.Enums;

namespace WolverineTool.Services
{
    /// <summary>
    /// The V3 Pro is USB VID 0x1532 / PID 0x0A3F on the cable and through the HyperSpeed dongle. The cable
    /// powers it, so the USB device exists even when the controller is off; only when the controller
    /// really answers does Windows add a child "USB\VID_045E&amp;PID_02FF&amp;IG_00\…" (Xbox game controller).
    /// Verified on cable 2026-11-26 (off / lit but not fully on → no child; fully on → child).
    /// </summary>
    public partial class DevicePresenceService : IDevicePresenceService
    {
        private const string Match = "VID_1532&PID_0A3F";
        private const string Enumerator = "USB";
        private const int CmGetIdListFilterEnumerator = 0x1;
        private const int CmGetIdListFilterPresent = 0x100;
        private const int CrSuccess = 0;

        public PresenceResult? Check()
        {
            try
            {
                const int flags = CmGetIdListFilterEnumerator | CmGetIdListFilterPresent;

                if (CM_Get_Device_ID_List_Size(out var length, Enumerator, flags) != CrSuccess || length <= 0)
                    return null;

                var buffer = new char[length];

                if (CM_Get_Device_ID_List(Enumerator, buffer, length, flags) != CrSuccess)
                    return null;

                var ids = new string(buffer)
                    .Split('\0', StringSplitOptions.RemoveEmptyEntries)
                    .Where(id => id.Contains(Match, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                return new PresenceResult(StateOf(ids), ids);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Presence StateOf(List<string> ids)
        {
            if (ids.Count == 0)
                return Presence.Absent;

            foreach (var id in ids)
            {
                if (CM_Locate_DevNode(out var device, id, 0) == CrSuccess && CM_Get_Child(out _, device, 0) == CrSuccess)
                    return Presence.On;
            }

            return Presence.Off;
        }

        [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int CM_Get_Device_ID_List_Size(out int length, string? filter, int flags);

        [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int CM_Get_Device_ID_List(string? filter, [Out] char[] buffer, int length, int flags);

        [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int CM_Locate_DevNode(out uint devInst, string deviceId, int flags);

        [LibraryImport("cfgmgr32.dll")]
        private static partial int CM_Get_Child(out uint child, uint devInst, int flags);
    }
}