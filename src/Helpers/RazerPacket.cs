using VR.WolverineTool.Models.Device;

namespace VR.WolverineTool.Helpers
{
    /// <summary>
    /// Razer's 90-byte HID packet, sent as feature report 4 (91 bytes with the report id):
    /// status, transaction id, remaining packets (2), protocol type, data size, command class, command id,
    /// 80 data bytes, checksum (XOR of packet bytes 2..87), reserved.
    /// </summary>
    public static class RazerPacket
    {
        public const byte ReportId = 4;
        public const int ReportLength = 91;
        public const int MaxData = 80;

        // Offsets in the report (packet offset + 1 for the report id).
        private const int StatusOffset = 1;

        private const int TransactionOffset = 2;
        private const int SizeOffset = 6;
        private const int ClassOffset = 7;
        private const int IdOffset = 8;
        private const int DataOffset = 9;
        private const int ChecksumOffset = 89;

        public static byte[] Build(byte transactionId, RazerCommand command, ReadOnlySpan<byte> arguments)
        {
            if (arguments.Length > MaxData)
                throw new ArgumentException($"at most {MaxData} argument bytes", nameof(arguments));

            var report = new byte[ReportLength];
            report[0] = ReportId;
            report[TransactionOffset] = transactionId;
            report[SizeOffset] = command.Size;
            report[ClassOffset] = command.Class;
            report[IdOffset] = command.Id;
            arguments.CopyTo(report.AsSpan(DataOffset));
            report[ChecksumOffset] = Checksum(report);

            return report;
        }

        public static byte Checksum(ReadOnlySpan<byte> report)
        {
            byte checksum = 0;

            // Packet bytes 2..87 = report bytes 3..88.
            for (var i = 3; i < ChecksumOffset; i++)
                checksum ^= report[i];

            return checksum;
        }

        /// <summary>A blank buffer for GetFeature.</summary>
        public static byte[] NewReadBuffer()
        {
            var buffer = new byte[ReportLength];
            buffer[0] = ReportId;

            return buffer;
        }

        /// <summary>
        /// The reply to <paramref name="command"/> with <paramref name="transactionId"/>, or null when the report
        /// belongs to something else or the controller is still busy (keep polling).
        /// </summary>
        public static RazerResponse? Match(ReadOnlySpan<byte> report, byte transactionId, RazerCommand command)
        {
            if (report.Length < ReportLength || report[0] != ReportId)
                return null;

            if (report[TransactionOffset] != transactionId || report[ClassOffset] != command.Class || report[IdOffset] != command.Id)
                return null;

            var status = report[StatusOffset];

            if (status is 0 or RazerResponse.Busy)
                return null;

            var size = Math.Min((int)report[SizeOffset], MaxData);

            return new RazerResponse(status, report.Slice(DataOffset, size).ToArray());
        }
    }
}