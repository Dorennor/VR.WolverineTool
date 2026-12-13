namespace WolverineTool.Helpers
{
    /// <summary>
    /// Polling rate codes of Razer's protocol (Synapse's RATE_* table). Synapse offers 250 Hz (standard) and 1000 Hz
    /// (the faster mode for the cable only) for the Wolverine V3 Pro, so the app offers those two.
    /// </summary>
    public static class PollingRates
    {
        /// <summary>
        /// A profile without its own rate: it follows the global setting (the default). Older files have this too.
        /// </summary>
        public const int Global = 0;

        public const int Standard = 250;

        private static readonly (int Hz, byte Code)[] Table =
        [
            (1000, 1), (500, 2), (333, 3), (250, 4), (200, 5), (125, 8), (100, 10),
        ];

        /// <summary>Null for an unknown code.</summary>
        public static int? ToHz(byte code)
        {
            foreach (var (hz, value) in Table)
            {
                if (value == code)
                    return hz;
            }

            return null;
        }

        /// <summary>
        /// A value from Razer's Xbox-mode library, whose unit isn't documented: 100 and up = Hz, 1..10 = a rate code.
        /// Null (and nothing offered) for anything else or a rate the controller doesn't know.
        /// </summary>
        public static int? FromLibrary(int raw, out bool isCode)
        {
            isCode = raw is > 0 and <= byte.MaxValue && ToHz((byte)raw) != null;

            if (isCode)
                return ToHz((byte)raw);

            foreach (var (hz, _) in Table)
            {
                if (hz == raw)
                    return hz;
            }

            return null;
        }

        public static byte ToCode(int hz)
        {
            foreach (var (value, code) in Table)
            {
                if (value == hz)
                    return code;
            }

            throw new ArgumentOutOfRangeException(nameof(hz), hz, "not a polling rate the controller knows");
        }
    }
}
