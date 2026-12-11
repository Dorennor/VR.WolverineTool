namespace WolverineTool.Helpers
{
    /// <summary>Razer's native structs keep 12-bit ADC values as a high and a low byte.</summary>
    public static class AdcBytes
    {
        public static int Word(byte high, byte low)
        {
            return (high << 8) | low;
        }

        public static byte High(int value)
        {
            return (byte)((value >> 8) & 0xFF);
        }

        public static byte Low(int value)
        {
            return (byte)(value & 0xFF);
        }
    }
}