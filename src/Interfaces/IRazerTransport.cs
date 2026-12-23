namespace VR.WolverineTool.Interfaces
{
    /// <summary>Raw feature-report access to the controller's configuration channel (PC mode: HID, Xbox mode: GIP).</summary>
    public interface IRazerTransport : IDisposable
    {
        /// <summary>Data bytes one packet can carry.</summary>
        int MaxData { get; }

        /// <summary>Sends a full report (report id first). False when Windows refused it (unplugged, mode switched).</summary>
        bool SetFeature(byte[] report);

        /// <summary>Reads a report into <paramref name="buffer"/> (report id preset by the caller).</summary>
        bool GetFeature(byte[] buffer);
    }
}