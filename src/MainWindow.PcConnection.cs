using VR.WolverineTool.Models.Device;
using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool
{
    /// <summary>
    /// PC mode: cable and dongle have the same USB id, and while both are plugged in Windows lists two configuration
    /// interfaces (only one reaches the controller). Follow the controller when it moves between them: a newly appeared
    /// interface (cable plugged in) wins, and losing the open one (cable unplugged) reconnects to what is left.
    /// </summary>
    public partial class MainWindow
    {
        /// <summary>The configuration interface the PC-mode session has open.</summary>
        private string? pcPath;

        /// <summary>The interfaces seen at the last presence check.</summary>
        private HashSet<string> seenPcPaths = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>A newly appeared interface to connect to next.</summary>
        private string? nextPcPath;

        private void FollowPcConnection(PresenceResult result)
        {
            // Switching now would cut the write in half: the change is noticed again right after it.
            if (this.writing)
                return;

            var paths = result.ConfigPaths ?? [];
            var fresh = paths.Where(p => !this.seenPcPaths.Contains(p)).ToList();
            var first = this.seenPcPaths.Count == 0;
            this.seenPcPaths = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);

            if (this.device is not { Mode: ControllerMode.Pc } || result is not { Mode: ControllerMode.Pc, State: Presence.On } || this.pcPath == null)
                return;

            if (!paths.Contains(this.pcPath, StringComparer.OrdinalIgnoreCase))
            {
                this.Log("PC mode: the open connection went away (cable / dongle changed), switching");
                this.SwitchPcConnection(null);
            }
            else if (!first && fresh.Count > 0)
            {
                this.Log("PC mode: a new connection appeared (cable / dongle changed), switching to it");
                this.SwitchPcConnection(fresh[0]);
            }
        }

        private void SwitchPcConnection(string? preferred)
        {
            this.nextPcPath = preferred;

            if (this.device != null)
                this.OnControllerRemoved(this.device.Id);

            // Let this presence check connect again.
            this.presence = null;
        }

        private string? ChoosePcPath(PresenceResult result)
        {
            var preferred = this.nextPcPath;
            this.nextPcPath = null;

            var paths = result.ConfigPaths ?? [];

            if (preferred != null && paths.Contains(preferred, StringComparer.OrdinalIgnoreCase))
                return preferred;

            // Otherwise stay on the interface that worked.
            if (this.pcPath != null && paths.Contains(this.pcPath, StringComparer.OrdinalIgnoreCase))
                return this.pcPath;

            return result.ConfigPath;
        }
    }
}