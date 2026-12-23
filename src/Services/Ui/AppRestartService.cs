using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Views;

namespace VR.WolverineTool.Services.Ui
{
    public partial class AppRestartService : IAppRestartService
    {
        /// <summary>ASFW_ANY: any process may bring its window to the front.</summary>
        private const int AnyProcess = -1;

        private readonly IAppLog log;
        private Func<bool>? canRestart;
        private Action? saveSession;

        public AppRestartService(IAppLog log)
        {
            this.log = log;
        }

        public void Register(Func<bool> canRestart, Action saveSession)
        {
            this.canRestart = canRestart;
            this.saveSession = saveSession;
        }

        public bool CanRestart()
        {
            return this.canRestart?.Invoke() != false;
        }

        /// <remarks>
        /// The new instance starts ~3 s after this one has exited (ping as a portable sleep), when its log and session files are closed.
        /// </remarks>
        public void Restart()
        {
            try
            {
                var executable = Environment.ProcessPath ?? throw new InvalidOperationException("unknown program path");
                this.log.Write("restarting app");
                this.saveSession?.Invoke();

                // The new instance must come to the front: the controller only talks to the foreground app.
                AllowSetForegroundWindow(AnyProcess);

                var start = new ProcessStartInfo("cmd.exe", $"/c ping -n 4 127.0.0.1 >nul & start \"\" \"{executable}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                };

                Process.Start(start);
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                this.log.Write("restart failed: " + ex.Message);
                MessageDialog.Show(Application.Current.MainWindow, Loc.F("M.RestartFailed", ex.Message), kind: DialogKind.Error);
            }
        }

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool AllowSetForegroundWindow(int processId);
    }
}