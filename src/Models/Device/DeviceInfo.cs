using WolverineTool.Helpers;
using WolverineTool.Localization;
using WolverineTool.Models.Enums;

namespace WolverineTool.Models.Device
{
    public record DeviceInfo(string Id, string Name, string Firmware, int Battery, int ActiveSlot, int ConnectionTypeRaw = -1, uint DockFwRaw = 0, string RadioFirmware = FirmwareVersion.Zero, ControllerMode Mode = ControllerMode.Xbox, string Serial = "", int Charging = BatteryText.Unknown)
    {
        /// <summary>Dongle firmware value when no dongle is in the path.</summary>
        public const uint NoDongle = 0xFFFFFFFF;

        /// <summary>Dongle (dock) firmware, or null when no dongle is in the path / it couldn't be read.</summary>
        public string? DongleFirmware
        {
            get
            {
                if (this.DockFwRaw is 0 or NoDongle)
                    return null;

                return FirmwareVersion.Format((int)this.DockFwRaw);
            }
        }

        /// <summary>Same rule as Razer's updater: dongle firmware 0xFFFFFFFF = no dongle in the path → cable; 0 = could not be read.</summary>
        public string Connection
        {
            get
            {
                if (this.DockFwRaw == NoDongle)
                    return Loc.T("Conn.Cable");

                if (this.DockFwRaw == 0)
                    return Loc.T("Conn.Unknown");

                return Loc.T("Conn.Dongle");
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

        public string ConnectionDebug => $"getConnectionType={this.ConnectionTypeRaw}, dongle FW=0x{this.DockFwRaw:X8}";
    }
}