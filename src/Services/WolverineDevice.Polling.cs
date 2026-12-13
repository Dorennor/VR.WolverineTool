using WolverineTool.Helpers;
using WolverineTool.Interfaces;

namespace WolverineTool.Services
{
    /// <summary>
    /// The controller-wide polling rate in Xbox mode, through Razer's library (getPollingRate / setPollingRate).
    /// Razer's own Xbox app never calls them, so the unit isn't documented: the read decides (see
    /// <see cref="PollingRates.FromLibrary"/>) and a write uses the same form, verified by reading back.
    /// </summary>
    public partial class WolverineDevice : IPollingDevice
    {
        private bool pollingAsCode;

        public Task<int?> ReadGlobalPollingAsync()
        {
            return this.Run(this.ReadGlobalPolling);
        }

        public Task<bool> WriteGlobalPollingAsync(int hz)
        {
            return this.Run(() =>
            {
                int raw;

                if (this.pollingAsCode)
                    raw = PollingRates.ToCode(hz);
                else
                    raw = hz;

                var ok = this.Do($"setPollingRate({raw})", () => this.controller.setPollingRate(raw));
                var readBack = this.ReadGlobalPolling();
                this.log.Write($"global polling write {hz} Hz (raw {raw}) -> {ok}; read back {readBack}");

                return ok && readBack == hz;
            });
        }

        /// <summary>Xbox mode has no per-slot rate.</summary>
        public Task SyncProfilePollingAsync(IReadOnlyList<int> slots)
        {
            return Task.CompletedTask;
        }

        private int? ReadGlobalPolling()
        {
            var raw = this.SafeCall(this.controller.getPollingRate, -1, "getPollingRate");
            var hz = PollingRates.FromLibrary(raw, out this.pollingAsCode);
            this.log.Write($"getPollingRate = {raw} -> {hz?.ToString() ?? "unknown"} Hz");

            return hz;
        }
    }
}
