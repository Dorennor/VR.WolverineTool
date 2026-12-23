using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;

namespace VR.WolverineTool.Tests.Fakes
{
    /// <summary>
    /// Answers Razer protocol requests like the controller does: replies are looked up by class, command and the leading
    /// argument bytes. Unknown requests get "not supported". <see cref="BusyReplies"/> makes the next polls report busy.
    /// A set command stores its payload as the new reply of the matching get command (the real layouts mirror each other).
    /// </summary>
    public class FakeRazerController : IRazerTransport
    {
        private readonly List<(byte Class, byte Id, byte[] Arguments, byte Status, byte[] Data)> replies = [];
        private readonly List<byte[]> writes = [];
        private byte[]? lastRequest;

        public List<byte[]> Requests { get; } = [];

        public int MaxData { get; set; } = RazerPacket.MaxData;

        public int BusyReplies { get; set; }

        /// <summary>Xbox mode: while closed, requests arrive but replies are lost.</summary>
        public FakeGate? Gate { get; set; }

        /// <summary>After this many requests the user switches to another window (once).</summary>
        public int HideAfter { get; set; } = int.MaxValue;

        /// <summary>A command that never gets an answer.</summary>
        public (byte Class, byte Id)? SilentCommand { get; set; }

        /// <summary>The set requests: class, id, then the payload.</summary>
        public IReadOnlyList<byte[]> Writes => this.writes;

        public bool Disposed { get; private set; }

        /// <summary>Replies to class/id with these leading arguments. Later entries win over earlier ones.</summary>
        public FakeRazerController On(byte commandClass, byte id, byte[] arguments, params byte[] data)
        {
            this.replies.Insert(0, (commandClass, id, arguments, 2, data));

            return this;
        }

        public FakeRazerController Fail(byte commandClass, byte id, byte[] arguments)
        {
            this.replies.Insert(0, (commandClass, id, arguments, 3, []));

            return this;
        }

        public bool SetFeature(byte[] report)
        {
            this.lastRequest = (byte[])report.Clone();
            this.Requests.Add(this.lastRequest);

            if (this.Gate != null && this.Requests.Count >= this.HideAfter)
            {
                this.HideAfter = int.MaxValue;
                this.Gate.IsOpen = false;
            }

            return true;
        }

        public bool GetFeature(byte[] buffer)
        {
            if (this.lastRequest == null || this.Gate is { IsOpen: false } || this.SilentCommand == (this.lastRequest[7], this.lastRequest[8]))
                return true;

            var request = this.lastRequest;
            Array.Copy(request, buffer, RazerPacket.ReportLength);

            if (this.BusyReplies > 0)
            {
                this.BusyReplies--;
                buffer[1] = 1;

                return true;
            }

            var arguments = request[9..89];

            if ((request[8] & 0x80) == 0)
            {
                this.Store(request[7], request[8], arguments[..request[6]], buffer);

                return true;
            }

            var match = this.replies.FirstOrDefault(r => r.Class == request[7] && r.Id == request[8] && arguments.AsSpan().StartsWith(r.Arguments));

            if (match.Data == null)
            {
                buffer[1] = 5;

                return true;
            }

            buffer[1] = match.Status;
            Array.Clear(buffer, 9, 80);
            match.Data.CopyTo(buffer, 9);

            return true;
        }

        private void Store(byte commandClass, byte id, byte[] payload, byte[] buffer)
        {
            this.writes.Add([commandClass, id, .. payload]);
            var getId = (byte)(id | 0x80);
            var index = this.replies.FindIndex(r => r.Class == commandClass && r.Id == getId && payload.AsSpan().StartsWith(r.Arguments));

            if (index < 0)
            {
                buffer[1] = 5;

                return;
            }

            var reply = this.replies[index];
            this.replies[index] = (reply.Class, reply.Id, reply.Arguments, 2, payload);
            buffer[1] = 2;
        }

        public void Dispose()
        {
            this.Disposed = true;
            GC.SuppressFinalize(this);
        }

        /// <summary>The controller as read on 2026-12-12 (firmware 2.04, cable), slot 1 = "Bloodborne".</summary>
        public static FakeRazerController Bloodborne()
        {
            var fake = new FakeRazerController()
                .On(0x00, 0x81, [], 0x02, 0x04)
                .On(0x00, 0x82, [], "123456C12345678"u8.ToArray())
                .On(0x00, 0xB4, [0, 0, 0], NamePart(0))
                .On(0x00, 0xB4, [0, 0, 40], NamePart(40))
                .On(0x05, 0x81, [], 0x04, 0x01, 0x02, 0x03, 0x04)
                .On(0x05, 0x84, [], 0x01)
                .On(0x07, 0x80, [], 0x00, 0xFF)
                .On(0x07, 0x83, [], 0x84, 0x03)
                .On(0x00, 0x85, [], 0x01)
                .On(0x0C, 0x98, [], Convert.FromHexString("08BE07AC07E9080C0617065A"))
                .On(0x0C, 0x99, [1], Calibration("01089D03390D7107EB02FD0C9B"))
                .On(0x0C, 0x99, [2], Calibration("0200000000000000000000000007DB032F0CB407FD03800D39"))
                .On(0x0C, 0x99, [4], Calibration("0400000000000000000000000000000000000000000000000000A405CE"))
                .On(0x0C, 0x99, [8], Calibration("080000000000000000000000000000000000000000000000000000000000A40615"));

            for (byte slot = 1; slot <= 4; slot++)
            {
                byte[] name = [slot, 0x00, 0x00, 0x00, 0x50, .. System.Text.Encoding.Unicode.GetBytes(SlotName(slot))];
                fake.On(0x05, 0x88, [slot], name)
                    .On(0x00, 0x8E, [slot], slot, 0x01)
                    .On(0x02, 0x8C, [slot, 16], slot, 16, 0, 0x10, 1, 0x22)
                    .On(0x02, 0x8C, [slot, 17], slot, 17, 0, 0x10, 1, 0x23)
                    .On(0x02, 0x8C, [slot, 18], slot, 18, 0, 0x10, 1, 0x2C)
                    .On(0x02, 0x8C, [slot, 19], slot, 19, 0, 0x10, 1, 0x21)
                    .On(0x02, 0x8C, [slot, 20], slot, 20, 0, 0x10, 1, 0x2D)
                    .On(0x02, 0x8C, [slot, 21], slot, 21, 0, 0x10, 1, 0x20)
                    .On(0x0C, 0x86, [slot], slot, 5, 0x43)
                    .On(0x0C, 0x97, [slot], slot, 1)
                    .On(0x0F, 0x84, [slot], slot, 0, 0x3F)
                    .On(0x0F, 0x82, [slot], slot, 0, 0x0D, 0, 0, 8, 0x00, 0xFF, 0x00);

                // Sticks and triggers: 1 = left, 2 = right.
                for (byte side = 1; side <= 2; side++)
                {
                    fake.On(0x0C, 0x82, [slot, side], slot, side, 0x32)
                        .On(0x0C, 0x85, [slot, side], slot, side, 0x00, 0x07, 0, 0, 0, 0, 1)
                        .On(0x0C, 0x92, [slot, side], slot, side, 0)
                        .On(0x0C, 0x95, [slot, side], slot, side, 0)
                        .On(0x0C, 0x93, [slot, side], slot, side, 0, 100)
                        .On(0x0C, 0x96, [slot, side], slot, side, 10, 0);
                }
            }

            return fake;
        }

        /// <summary>A 51-byte calibration reply as read on 2026-12-13 (zero-padded).</summary>
        private static byte[] Calibration(string hex)
        {
            var data = new byte[51];
            Convert.FromHexString(hex).CopyTo(data, 0);

            return data;
        }

        /// <summary>Half of the controller's own name (Xbox mode): 0, offset (2), size (2), 40 bytes.</summary>
        private static byte[] NamePart(byte offset)
        {
            var text = new byte[80];
            System.Text.Encoding.Unicode.GetBytes("Razer Wolverine V3 Pro").CopyTo(text, 0);

            return [0, 0, offset, 0, 80, .. text.AsSpan(offset, 40)];
        }

        private static string SlotName(byte slot)
        {
            if (slot == 1)
                return "Bloodborne";

            return "Slot " + slot;
        }
    }
}