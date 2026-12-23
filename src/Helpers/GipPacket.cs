using System.Buffers.Binary;

namespace VR.WolverineTool.Helpers
{
    /// <summary>
    /// Xbox mode carries the same Razer packet as PC mode, only shorter: 60 bytes (50 of data) inside a GIP message.
    /// This converts between it and the 91-byte HID report the protocol code works with (docs/xbox-mode-protocol.md).
    /// </summary>
    public static class GipPacket
    {
        public const int HeaderLength = 20;
        public const int PacketLength = 60;
        public const int MaxData = 50;
        public const byte RequestCommand = 0x0F;
        public const byte ReplyCommand = 0x10;

        private const int CommandOffset = 8;
        private const int LengthOffset = 12;
        private const int ChecksumOffset = 58;
        private const int FirstChecksumByte = 2;

        /// <summary>The GIP message for a HID report, or null when its data doesn't fit.</summary>
        public static byte[]? FromReport(ulong deviceId, ReadOnlySpan<byte> report)
        {
            // Report = report id + packet; the packet's checksum sits behind the 80 data bytes.
            var data = report[1..(RazerPacket.ReportLength - 2)];

            if (data[ChecksumOffset..].ContainsAnyExcept((byte)0))
                return null;

            var message = new byte[HeaderLength + PacketLength];
            BinaryPrimitives.WriteUInt64LittleEndian(message, deviceId);
            message[CommandOffset] = RequestCommand;
            BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(LengthOffset), PacketLength);
            var packet = message.AsSpan(HeaderLength);
            data[..ChecksumOffset].CopyTo(packet);
            packet[ChecksumOffset] = Checksum(packet);

            return message;
        }

        /// <summary>Writes a reply packet into a HID report buffer. False when it is damaged.</summary>
        public static bool ToReport(ReadOnlySpan<byte> packet, Span<byte> report)
        {
            if (packet.Length < PacketLength || packet[ChecksumOffset] != Checksum(packet))
                return false;

            report.Clear();
            report[0] = RazerPacket.ReportId;
            packet[..ChecksumOffset].CopyTo(report[1..]);

            return true;
        }

        private static byte Checksum(ReadOnlySpan<byte> packet)
        {
            byte checksum = 0;

            for (var i = FirstChecksumByte; i < ChecksumOffset; i++)
                checksum ^= packet[i];

            return checksum;
        }
    }
}
