using System.Runtime.InteropServices;

using VR.WolverineTool.Interfaces;

namespace VR.WolverineTool.Services.Device
{
    /// <summary>The driver's own rule: open while a window of this process is in front. Callable from any thread.</summary>
    public partial class ForegroundGate : IForegroundGate
    {
        public bool IsOpen
        {
            get
            {
                _ = GetWindowThreadProcessId(GetForegroundWindow(), out var processId);

                return processId == Environment.ProcessId;
            }
        }

        [LibraryImport("user32.dll")]
        private static partial IntPtr GetForegroundWindow();

        [LibraryImport("user32.dll")]
        private static partial uint GetWindowThreadProcessId(IntPtr window, out int processId);
    }
}
