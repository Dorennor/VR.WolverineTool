using System.IO;
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;

namespace VR.WolverineTool.Services.Device
{
    /// <summary>Feature reports over Windows' HID driver (hid.dll). Shared access, so Synapse and others may keep it open too.</summary>
    public partial class HidFeatureTransport : IRazerTransport
    {
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint FileShareReadWrite = 3;
        private const uint OpenExisting = 3;

        private readonly SafeFileHandle handle;
        private bool disposed;

        public HidFeatureTransport(string devicePath)
        {
            this.handle = CreateFile(devicePath, GenericRead | GenericWrite, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);

            if (this.handle.IsInvalid)
                throw new IOException($"can't open the controller's HID interface (error {Marshal.GetLastPInvokeError()})");
        }

        public int MaxData => RazerPacket.MaxData;

        public bool SetFeature(byte[] report)
        {
            return HidD_SetFeature(this.handle, report, report.Length);
        }

        public bool GetFeature(byte[] buffer)
        {
            return HidD_GetFeature(this.handle, buffer, buffer.Length);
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

            if (disposing)
                this.handle.Dispose();

            this.disposed = true;
        }

        [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
        private static partial SafeFileHandle CreateFile(string fileName, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        [LibraryImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool HidD_SetFeature(SafeFileHandle device, byte[] report, int length);

        [LibraryImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool HidD_GetFeature(SafeFileHandle device, byte[] buffer, int length);
    }
}