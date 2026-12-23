namespace VR.WolverineTool.Interfaces
{
    /// <summary>
    /// App-wide log: one file per day in &lt;data&gt;\logs (app_yyyy-MM-dd.log; every launch that day appends to it)
    /// plus a live feed for the log panel. Thread-safe.
    /// </summary>
    public interface IAppLog
    {
        /// <summary>Every written line, raised on the writing thread.</summary>
        event Action<string>? Line;

        /// <summary>Log every native controller call (Settings → verbose logging).</summary>
        bool Verbose { get; }

        /// <summary>Start writing to the file; lines written before are kept and flushed then.</summary>
        void Start();

        void Write(string message);

        /// <summary>Delete log files older than the retention setting right away (e.g. after it was lowered).</summary>
        void ApplyRetention();
    }
}