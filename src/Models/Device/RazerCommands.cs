namespace VR.WolverineTool.Models.Device
{
    /// <summary>
    /// The commands this app uses, taken from Synapse 4's module for the Wolverine V3 Pro (product 2636) and
    /// verified on the controller (see docs/pc-mode-protocol.md). A set command has the get command's id without bit 7
    /// and the same byte layout as the get reply.
    /// </summary>
    public static class RazerCommands
    {
        public static readonly RazerCommand Firmware = new(2, 0x00, 0x81);
        public static readonly RazerCommand Serial = new(22, 0x00, 0x82);
        public static readonly RazerCommand PollingRate = new(1, 0x00, 0x85);
        public static readonly RazerCommand ProfilePollingRate = new(2, 0x00, 0x8E);

        /// <summary>Answers only through the HyperSpeed dongle (Synapse's "isDongle" test): major, minor, patch, build.</summary>
        public static readonly RazerCommand DockExtendedFirmware = new(4, 0x00, 0x93);

        /// <summary>Xbox mode only: 0, offset (2), size (2), 40 bytes of the name.</summary>
        public static readonly RazerCommand ControllerName = new(45, 0x00, 0xB4);

        public static readonly RazerCommand ButtonIdList = new(80, 0x02, 0x84);
        public static readonly RazerCommand ButtonAssignment = new(80, 0x02, 0x8C);

        public static readonly RazerCommand ProfileIdList = new(80, 0x05, 0x81);
        public static readonly RazerCommand ActiveProfile = new(1, 0x05, 0x84);
        public static readonly RazerCommand ProfileName = new(80, 0x05, 0x88);

        public static readonly RazerCommand BatteryLevel = new(2, 0x07, 0x80);
        public static readonly RazerCommand TimeToSleep = new(2, 0x07, 0x83);
        public static readonly RazerCommand ChargingStatus = new(2, 0x07, 0x84);

        public static readonly RazerCommand ClutchSensitivity = new(3, 0x0C, 0x82);
        public static readonly RazerCommand Deadzone = new(9, 0x0C, 0x85);
        public static readonly RazerCommand VibrationScaling = new(3, 0x0C, 0x86);
        public static readonly RazerCommand Circularity = new(3, 0x0C, 0x92);
        public static readonly RazerCommand TriggerRange = new(4, 0x0C, 0x93);
        public static readonly RazerCommand TriggerMode = new(3, 0x0C, 0x95);
        public static readonly RazerCommand DigitalTrigger = new(4, 0x0C, 0x96);
        public static readonly RazerCommand IgnoreDiagonals = new(2, 0x0C, 0x97);

        /// <summary>Lx, Ly, Rx, Ry, Lt, Rt: 16-bit big-endian raw sensor counts (same units as Xbox mode's ADC read).</summary>
        public static readonly RazerCommand RawAnalog = new(80, 0x0C, 0x98);

        /// <summary>Args: analog id (1 left stick, 2 right stick, 4 LT, 8 RT). Reply: id + 16 big-endian values, see docs.</summary>
        public static readonly RazerCommand AnalogCalibration = new(51, 0x0C, 0x99);

        public static readonly RazerCommand ChromaEffect = new(80, 0x0F, 0x82);
        public static readonly RazerCommand ChromaBrightness = new(3, 0x0F, 0x84);

        public static readonly RazerCommand SetControllerName = new(45, 0x00, 0x34);
        public static readonly RazerCommand SetButtonAssignment = new(80, 0x02, 0x0C);
        public static readonly RazerCommand SetActiveProfile = new(1, 0x05, 0x04);
        public static readonly RazerCommand SetProfileName = new(80, 0x05, 0x08);
        public static readonly RazerCommand SetTimeToSleep = new(2, 0x07, 0x03);
        public static readonly RazerCommand SetPollingRate = new(1, 0x00, 0x05);
        public static readonly RazerCommand SetProfilePollingRate = new(2, 0x00, 0x0E);
        public static readonly RazerCommand SetClutchSensitivity = new(3, 0x0C, 0x02);
        public static readonly RazerCommand SetDeadzone = new(9, 0x0C, 0x05);
        public static readonly RazerCommand SetVibrationScaling = new(3, 0x0C, 0x06);
        public static readonly RazerCommand SetCircularity = new(3, 0x0C, 0x12);
        public static readonly RazerCommand SetTriggerRange = new(4, 0x0C, 0x13);
        public static readonly RazerCommand SetTriggerMode = new(3, 0x0C, 0x15);
        public static readonly RazerCommand SetDigitalTrigger = new(4, 0x0C, 0x16);
        public static readonly RazerCommand SetIgnoreDiagonals = new(2, 0x0C, 0x17);
        public static readonly RazerCommand SetChromaEffect = new(80, 0x0F, 0x02);
        public static readonly RazerCommand SetChromaBrightness = new(3, 0x0F, 0x04);

        /// <summary>Same layout as the get reply; only the fields of the given analog id are used (Synapse fills the rest with 0).</summary>
        public static readonly RazerCommand SetAnalogCalibration = new(51, 0x0C, 0x19);

        /// <summary>
        /// The only set commands the app may send: profile settings, the controller's name, plus stick calibration from the calibration window. Never device mode, reset or firmware.
        /// </summary>
        public static readonly IReadOnlySet<RazerCommand> Writable = new HashSet<RazerCommand>
        {
            SetControllerName,
            SetButtonAssignment,
            SetActiveProfile,
            SetProfileName,
            SetTimeToSleep,
            SetPollingRate,
            SetProfilePollingRate,
            SetClutchSensitivity,
            SetDeadzone,
            SetVibrationScaling,
            SetCircularity,
            SetTriggerRange,
            SetTriggerMode,
            SetDigitalTrigger,
            SetIgnoreDiagonals,
            SetChromaEffect,
            SetChromaBrightness,
            SetAnalogCalibration,
        };
    }
}