using System.Runtime.InteropServices;

namespace WolverineTool.Native;

/// <summary>
/// Gives the current (UI) thread a CoreWindow by initializing UWP XAML Islands
/// (Windows.UI.Xaml.Hosting.WindowsXamlManager.InitializeForCurrentThread).
/// Done through raw WinRT activation so we don't need the UWP XAML projection.
/// </summary>
internal static class CoreWindowShim
{
    private static object? _keepAlive;

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string src, int len, out IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    // IWindowsXamlManagerStatics {28258A12-7D82-505B-B210-712B04A58882}
    private static Guid IID_IWindowsXamlManagerStatics = new("28258A12-7D82-505B-B210-712B04A58882");

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int InitializeForCurrentThreadFn(IntPtr @this, out IntPtr result);

    public static void EnsureForCurrentThread(Action<string> log)
    {
        if (_keepAlive != null) return;

        const string cls = "Windows.UI.Xaml.Hosting.WindowsXamlManager";
        WindowsCreateString(cls, cls.Length, out var hs);
        try
        {
            int hr = RoGetActivationFactory(hs, ref IID_IWindowsXamlManagerStatics, out var factory);
            if (hr < 0) { log($"XAML Islands: RoGetActivationFactory hr=0x{hr:X8}"); return; }

            // vtable: IUnknown(3) + IInspectable(3) -> slot 6 = InitializeForCurrentThread
            var vtbl = Marshal.ReadIntPtr(factory);
            var fn = Marshal.GetDelegateForFunctionPointer<InitializeForCurrentThreadFn>(Marshal.ReadIntPtr(vtbl, 6 * IntPtr.Size));
            hr = fn(factory, out var manager);
            Marshal.Release(factory);
            if (hr < 0) { log($"XAML Islands: InitializeForCurrentThread hr=0x{hr:X8}"); return; }

            _keepAlive = manager; // keep the manager (and the CoreWindow) alive for the app lifetime
            log("XAML Islands initialized (CoreWindow available on UI thread)");
        }
        finally
        {
            WindowsDeleteString(hs);
        }
    }
}
