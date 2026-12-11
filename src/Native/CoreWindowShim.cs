using System.Runtime.InteropServices;

using WolverineTool.Interfaces;

namespace WolverineTool.Native
{
    /// <summary>
    /// Gives the current (UI) thread a CoreWindow by initializing UWP XAML Islands
    /// (Windows.UI.Xaml.Hosting.WindowsXamlManager.InitializeForCurrentThread); Razer's ControllerAPIs.Hailey needs one.
    /// Done through raw WinRT activation so we don't need the UWP XAML projection. It can be created only once per process.
    /// </summary>
    internal static partial class CoreWindowShim
    {
        private const string XamlManagerClass = "Windows.UI.Xaml.Hosting.WindowsXamlManager";

        /// <summary>vtable: IUnknown (3) + IInspectable (3) → slot 6 = InitializeForCurrentThread.</summary>
        private const int InitializeForCurrentThreadSlot = 6;

        /// <summary>IWindowsXamlManagerStatics.</summary>
        private static readonly Guid WindowsXamlManagerStaticsId = new("28258A12-7D82-505B-B210-712B04A58882");

        /// <summary>Keeps the manager (and the CoreWindow) alive for the app lifetime.</summary>
        private static IntPtr keepAlive;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int InitializeForCurrentThreadFn(IntPtr self, out IntPtr result);

        public static void EnsureForCurrentThread(IAppLog log)
        {
            if (keepAlive != IntPtr.Zero)
                return;

            WindowsCreateString(XamlManagerClass, XamlManagerClass.Length, out var className);

            try
            {
                var interfaceId = WindowsXamlManagerStaticsId;
                var hr = RoGetActivationFactory(className, ref interfaceId, out var factory);

                if (hr < 0)
                {
                    log.Write($"XAML Islands: RoGetActivationFactory hr=0x{hr:X8}");

                    return;
                }

                var vtable = Marshal.ReadIntPtr(factory);
                var initialize = Marshal.GetDelegateForFunctionPointer<InitializeForCurrentThreadFn>(Marshal.ReadIntPtr(vtable, InitializeForCurrentThreadSlot * IntPtr.Size));
                hr = initialize(factory, out var manager);
                Marshal.Release(factory);

                if (hr < 0)
                {
                    log.Write($"XAML Islands: InitializeForCurrentThread hr=0x{hr:X8}");

                    return;
                }

                keepAlive = manager;
                log.Write("XAML Islands initialized (CoreWindow available on UI thread)");
            }
            finally
            {
                WindowsDeleteString(className);
            }
        }

        [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int WindowsCreateString(string source, int length, out IntPtr hstring);

        [LibraryImport("combase.dll")]
        private static partial int WindowsDeleteString(IntPtr hstring);

        [LibraryImport("combase.dll")]
        private static partial int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);
    }
}