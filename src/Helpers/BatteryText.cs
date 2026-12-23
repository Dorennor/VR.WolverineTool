using VR.WolverineTool.Localization;

namespace VR.WolverineTool.Helpers
{
    /// <summary>
    /// The battery as shown. The controller estimates its charge from the voltage: the value drifts by a few percent
    /// within minutes and reads high while charging (cable 99–100 %, the same battery on the dongle 84–90 %). So it is
    /// shown rounded to 5 % with the charging state, and the exact value goes to the tooltip and the log.
    /// </summary>
    public static class BatteryText
    {
        /// <summary>Unknown charging state.</summary>
        public const int Unknown = -1;

        /// <summary>Razer's "NoCharge_BatteryFull": not charging, or full while on the charger.</summary>
        public const int NotCharging = 0;

        public const int Charging = 1;
        public const int FastCharging = 4;
        public const int FullCharging = 5;

        public const int Step = 5;

        public static int Rounded(int percent)
        {
            var rounded = (int)Math.Round(percent / (double)Step, MidpointRounding.AwayFromZero) * Step;

            return Math.Clamp(rounded, 0, 100);
        }

        public static bool IsCharging(int status)
        {
            return status is Charging or FastCharging or FullCharging;
        }

        /// <summary>"≈85%", "≈85%, charging", "full" (on the cable, charging finished), "?" (unknown).</summary>
        public static string Format(int percent, int status, bool onCable)
        {
            if (percent < 0)
                return "?";

            if (onCable && status == NotCharging)
                return Loc.T("Bat.Full");

            var text = $"≈{Rounded(percent)}%";

            if (IsCharging(status))
                return Loc.F("Bat.Charging", text);

            return text;
        }
    }
}