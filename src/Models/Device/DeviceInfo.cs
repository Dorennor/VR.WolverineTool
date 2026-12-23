using VR.WolverineTool.Helpers;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.Models.Device
{
    /// <summary><paramref name="DongleFirmware"/>: null on the cable, and in Xbox mode, where the dongle doesn't tell it.</summary>
    public record DeviceInfo(string Id, string Name, string Firmware, int Battery, int ActiveSlot, ConnectionPath Path = ConnectionPath.Unknown, string? DongleFirmware = null, string RadioFirmware = FirmwareVersion.Zero, ControllerMode Mode = ControllerMode.Xbox, string Serial = "", int Charging = BatteryText.Unknown)
    {
        public string Connection
        {
            get
            {
                switch (this.Path)
                {
                    case ConnectionPath.Cable:
                        return Loc.T("Conn.Cable");

                    case ConnectionPath.Dongle:
                        return Loc.T("Conn.Dongle");

                    default:
                        return Loc.T("Conn.Unknown");
                }
            }
        }

        /// <summary>"USB cable · PC mode".</summary>
        public string ConnectionAndMode
        {
            get
            {
                if (this.Mode == ControllerMode.Pc)
                    return $"{this.Connection} · {Loc.T("Conn.PcMode")}";

                return $"{this.Connection} · {Loc.T("Conn.XboxMode")}";
            }
        }
    }
}
