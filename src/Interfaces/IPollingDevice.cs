namespace VR.WolverineTool.Interfaces
{
    /// <summary>The controller-wide polling rate (PC mode). Each profile can also carry its own, written with the slot.</summary>
    public interface IPollingDevice
    {
        /// <summary>Hz, or null when the read failed.</summary>
        Task<int?> ReadGlobalPollingAsync();

        /// <summary>Writes and verifies by reading back.</summary>
        Task<bool> WriteGlobalPollingAsync(int hz);

        /// <summary>Points the given slots' own rate at the global one (slots whose profile uses "Global").</summary>
        Task SyncProfilePollingAsync(IReadOnlyList<int> slots);
    }
}