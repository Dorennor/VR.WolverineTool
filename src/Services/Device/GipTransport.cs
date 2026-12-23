using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;

namespace VR.WolverineTool.Services.Device
{
    /// <summary>
    /// Xbox mode over Windows' own GIP driver (\\.\XboxGIP), without Razer's code. The driver passes replies on only
    /// while this process owns the foreground window; otherwise requests simply get no answer.
    /// </summary>
    public unsafe partial class GipTransport : IRazerTransport
    {
        private const string DevicePath = @"\\.\XboxGIP";
        private const ushort RazerVendorId = 0x1532;
        private const ushort WolverineProductId = 0x0A3F;
        private const uint GenericReadWrite = 0xC0000000;
        private const uint FileShareReadWrite = 3;
        private const uint OpenExisting = 3;
        private const uint FlagOverlapped = 0x40000000;

        /// <summary>Makes the driver announce the already connected controllers to this handle.</summary>
        private const uint ReenumerateCallerContext = 0x40001CD0;

        private const int ErrorIoPending = 997;
        private const byte ArrivalCommand = 0x02;
        private const int ArrivalLength = 12;
        private const int BufferLength = 4096;
        private const int ArrivalTimeoutMs = 2000;
        private const int ReplyWaitMs = 20;

        private readonly SafeFileHandle handle;
        private readonly Thread reader;
        private readonly ManualResetEventSlim arrived = new();
        private readonly BlockingCollection<byte[]> replies = [];
        private ulong deviceId;
        private volatile bool disposed;

        public GipTransport()
        {
            this.handle = CreateFile(DevicePath, GenericReadWrite, FileShareReadWrite, IntPtr.Zero, OpenExisting, FlagOverlapped, IntPtr.Zero);

            if (this.handle.IsInvalid)
                throw new IOException($"can't open Windows' Xbox controller driver (error {Marshal.GetLastPInvokeError()})");

            this.reader = new Thread(this.ReadLoop) { IsBackground = true, Name = "XboxGIP" };
            this.reader.Start();

            if (!this.Reenumerate() || !this.arrived.Wait(ArrivalTimeoutMs))
            {
                this.Dispose();

                throw new IOException("the Xbox controller driver doesn't list the controller");
            }
        }

        public int MaxData => GipPacket.MaxData;

        public bool SetFeature(byte[] report)
        {
            if (GipPacket.FromReport(this.deviceId, report) is not { } message)
                return false;

            // Late answers to an earlier request.
            while (this.replies.TryTake(out _))
            {
            }

            return this.Write(message);
        }

        /// <summary>Waits briefly for a reply; without one the buffer stays blank and the caller polls again. False when the controller went away.</summary>
        public bool GetFeature(byte[] buffer)
        {
            if (this.disposed || !this.reader.IsAlive)
                return false;

            if (this.replies.TryTake(out var packet, ReplyWaitMs))
                GipPacket.ToReport(packet, buffer);

            return true;
        }

        public void Dispose()
        {
            this.Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (this.disposed)
                return;

            this.disposed = true;

            if (!disposing)
                return;

            // The pending read must end before its handle goes away. Repeated: a read may start just after a cancel.
            do
            {
                CancelIoEx(this.handle, null);
            }
            while (!this.reader.Join(ReplyWaitMs));

            this.handle.Dispose();
            this.arrived.Dispose();
            this.replies.Dispose();
        }

        /// <summary>The low bit keeps the completion off any completion port.</summary>
        private static NativeOverlapped NewOverlapped(ManualResetEvent done)
        {
            return new NativeOverlapped { EventHandle = done.SafeWaitHandle.DangerousGetHandle() | 1 };
        }

        /// <summary>Waits for an overlapped call; the number of bytes, or -1 when it failed.</summary>
        private int Finish(bool started, NativeOverlapped* overlapped)
        {
            if (!started && Marshal.GetLastPInvokeError() != ErrorIoPending)
                return -1;

            if (!GetOverlappedResult(this.handle, overlapped, out var transferred, true))
                return -1;

            return transferred;
        }

        private bool Reenumerate()
        {
            using var done = new ManualResetEvent(false);
            var overlapped = NewOverlapped(done);

            return this.Finish(DeviceIoControl(this.handle, ReenumerateCallerContext, null, 0, null, 0, null, &overlapped), &overlapped) >= 0;
        }

        private bool Write(byte[] message)
        {
            using var done = new ManualResetEvent(false);
            var overlapped = NewOverlapped(done);

            fixed (byte* pointer = message)
                return this.Finish(WriteFile(this.handle, pointer, message.Length, null, &overlapped), &overlapped) >= 0;
        }

        private void ReadLoop()
        {
            using var done = new ManualResetEvent(false);
            var buffer = new byte[BufferLength];

            fixed (byte* pointer = buffer)
            {
                while (!this.disposed)
                {
                    var overlapped = NewOverlapped(done);
                    var length = this.Finish(ReadFile(this.handle, pointer, buffer.Length, null, &overlapped), &overlapped);

                    // The driver closes the handle's reads when the last controller goes away; presence polling reports it.
                    if (length < GipPacket.HeaderLength)
                        return;

                    this.OnMessage(buffer.AsSpan(0, length));
                }
            }
        }

        private void OnMessage(ReadOnlySpan<byte> message)
        {
            var sender = BinaryPrimitives.ReadUInt64LittleEndian(message);
            var payload = message[GipPacket.HeaderLength..];

            switch (message[8])
            {
                case ArrivalCommand when payload.Length >= ArrivalLength:
                    // Payload: device id (8), vendor id, product id. Other Xbox controllers are not ours.
                    if (BinaryPrimitives.ReadUInt16LittleEndian(payload[8..]) != RazerVendorId || BinaryPrimitives.ReadUInt16LittleEndian(payload[10..]) != WolverineProductId)
                        return;

                    if (this.arrived.IsSet)
                        return;

                    this.deviceId = sender;
                    this.arrived.Set();
                    break;

                case GipPacket.ReplyCommand when this.arrived.IsSet && sender == this.deviceId:
                    this.replies.Add(payload.ToArray());
                    break;

                default:
                    break;
            }
        }

        [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
        private static partial SafeFileHandle CreateFile(string fileName, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool ReadFile(SafeFileHandle file, byte* buffer, int length, int* read, NativeOverlapped* overlapped);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool WriteFile(SafeFileHandle file, byte* buffer, int length, int* written, NativeOverlapped* overlapped);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool DeviceIoControl(SafeFileHandle device, uint code, byte* input, int inputLength, byte* output, int outputLength, int* returned, NativeOverlapped* overlapped);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool GetOverlappedResult(SafeFileHandle file, NativeOverlapped* overlapped, out int transferred, [MarshalAs(UnmanagedType.Bool)] bool wait);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool CancelIoEx(SafeFileHandle file, NativeOverlapped* overlapped);
    }
}
