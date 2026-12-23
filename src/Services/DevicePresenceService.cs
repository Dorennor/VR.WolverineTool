using System.Runtime.InteropServices;

using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Models.Device;
using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.Services
{
    /// <summary>
    /// Xbox mode: USB VID 0x1532 / PID 0x0A3F on the cable and through the HyperSpeed dongle. The cable powers the
    /// controller, so the USB device exists even when it is off; only when the controller really answers does Windows
    /// add a child "USB\VID_045E&amp;PID_02FF&amp;IG_00\…" (Xbox game controller). Verified on cable 2026-11-26.
    /// PC mode: PID 0x0A4C, a composite device whose HID configuration interface (MI_01, collection 4) is what we
    /// talk to; it counts as "on" when Windows offers that interface. Verified on cable 2026-12-12.
    /// </summary>
    /// <remarks>
    /// LibraryImport looks functions up by their exact name: string functions need the "W" suffix (without it every
    /// check failed silently in 0.8.0).
    /// </remarks>
    public partial class DevicePresenceService : IDevicePresenceService
    {
        public const string XboxMatch = "VID_1532&PID_0A3F";
        public const string PcMatch = "VID_1532&PID_0A4C";
        public const string PcConfigMatch = "VID_1532&PID_0A4C&MI_01&COL04";

        private const string Enumerator = "USB";
        private const int CmGetIdListFilterEnumerator = 0x1;
        private const int CmGetIdListFilterPresent = 0x100;
        private const int CmGetDeviceInterfaceListPresent = 0x0;
        private const int CrSuccess = 0;

        private static readonly Guid HidInterface = new("4D1E55B2-F16F-11CF-88CB-001111000030");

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

                var ids = new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
                IReadOnlyList<string> configPaths = [];

                if (ids.Any(id => id.Contains(PcMatch, StringComparison.OrdinalIgnoreCase)))
                    configPaths = FindHidInterfaces(PcConfigMatch);

                return Interpret(ids, HasChild, configPaths);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Which mode and state the USB ids show. Xbox mode wins when both are present (it is the mode the app was built
        /// for, and both at once means a second controller or a stale entry).
        /// </summary>
        public static PresenceResult Interpret(IEnumerable<string> usbIds, Func<string, bool> hasChild, IReadOnlyList<string> pcConfigPaths)
        {
            var all = usbIds.ToList();
            var xbox = all.Where(id => id.Contains(XboxMatch, StringComparison.OrdinalIgnoreCase)).ToList();

            if (xbox.Count > 0)
            {
                var state = Presence.Off;

                if (xbox.Any(hasChild))
                    state = Presence.On;

                return new PresenceResult(state, xbox, ControllerMode.Xbox);
            }

            var pc = all.Where(id => id.Contains(PcMatch, StringComparison.OrdinalIgnoreCase)).ToList();

            if (pc.Count == 0)
                return new PresenceResult(Presence.Absent, [], ControllerMode.Xbox);

            if (pcConfigPaths.Count == 0)
                return new PresenceResult(Presence.Off, pc, ControllerMode.Pc);

            return new PresenceResult(Presence.On, pc, ControllerMode.Pc, pcConfigPaths);
        }

        private static bool HasChild(string id)
        {
            return CM_Locate_DevNode(out var device, id, 0) == CrSuccess && CM_Get_Child(out _, device, 0) == CrSuccess;
        }

        private static List<string> FindHidInterfaces(string match)
        {
            var guid = HidInterface;

            if (CM_Get_Device_Interface_List_Size(out var length, ref guid, null, CmGetDeviceInterfaceListPresent) != CrSuccess || length <= 1)
                return [];

            var buffer = new char[length];

            if (CM_Get_Device_Interface_List(ref guid, null, buffer, length, CmGetDeviceInterfaceListPresent) != CrSuccess)
                return [];

            return [.. new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(path => path.Contains(match, StringComparison.OrdinalIgnoreCase))];
        }

        [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_ID_List_SizeW", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int CM_Get_Device_ID_List_Size(out int length, string? filter, int flags);

        [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_ID_ListW", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int CM_Get_Device_ID_List(string? filter, [Out] char[] buffer, int length, int flags);

        [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Locate_DevNodeW", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int CM_Locate_DevNode(out uint devInst, string deviceId, int flags);

        [LibraryImport("cfgmgr32.dll")]
        private static partial int CM_Get_Child(out uint child, uint devInst, int flags);

        [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_List_SizeW", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int CM_Get_Device_Interface_List_Size(out int length, ref Guid interfaceClass, string? deviceId, int flags);

        [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_ListW", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int CM_Get_Device_Interface_List(ref Guid interfaceClass, string? deviceId, [Out] char[] buffer, int length, int flags);
    }
}