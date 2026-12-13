namespace WolverineTool.Interfaces
{
    /// <summary>Raw feature-report access to the controller's configuration interface (PC mode).</summary>
    public interface IRazerTransport : IDisposable
    {
        /// <summary>Sends a full report (report id first). False when Windows refused it (unplugged, mode switched).</summary>
        bool SetFeature(byte[] report);

        /// <summary>Reads a report into <paramref name="buffer"/> (report id preset by the caller).</summary>
        bool GetFeature(byte[] buffer);
    }
}
