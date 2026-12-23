using VR.WolverineTool.Models.Calibration;

namespace VR.WolverineTool.Interfaces
{
    /// <summary>
    /// Calibration backups per controller:
    ///   profiles\calibration\&lt;controller id&gt;\factory.json            first calibration ever read (never overwritten)
    ///   profiles\calibration\&lt;controller id&gt;\&lt;time&gt;_before-*.json   state captured before every calibration write
    /// </summary>
    public interface ICalibrationStore
    {
        string FactoryFile(string controllerId);

        /// <summary>Remember the very first (= factory or last-known-good) calibration. Only plausible reads are stored.</summary>
        bool SaveFactoryIfMissing(string controllerId, CalibrationSet set);

        /// <summary>Returns the written file.</summary>
        string SaveHistory(string controllerId, string label, CalibrationSet set);

        CalibrationSet? LoadFactory(string controllerId);

        /// <summary>Most recent "before" snapshot (the calibration as it was before the last change).</summary>
        CalibrationSet? LoadLatestBefore(string controllerId);
    }
}