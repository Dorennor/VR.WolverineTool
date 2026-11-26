using System.IO;
using System.Text.Json;
using WolverineTool.Device;
using WolverineTool.Model;

namespace WolverineTool.Storage;

/// <summary>
/// Calibration backups per controller:
///   profiles\calibration\&lt;controller id&gt;\factory.json            first calibration ever read (never overwritten)
///   profiles\calibration\&lt;controller id&gt;\&lt;time&gt;_before-*.json   state captured before every calibration write
/// </summary>
public sealed class CalibrationStore(string profilesRoot)
{
    private string Dir(string controllerId)
    {
        var safe = new string(controllerId.Where(char.IsLetterOrDigit).ToArray());
        return Path.Combine(profilesRoot, "calibration", safe.Length > 0 ? safe : "controller");
    }

    public string FactoryFile(string id) => Path.Combine(Dir(id), "factory.json");

    /// <summary>Remember the very first (= factory or last-known-good) calibration. Only plausible reads are stored.</summary>
    public bool SaveFactoryIfMissing(string id, CalibrationSet set)
    {
        if (!set.SticksPlausible || File.Exists(FactoryFile(id))) return false;
        SafeFile.WriteAllText(FactoryFile(id), JsonSerializer.Serialize(set, Json.Options));
        return true;
    }

    public string SaveHistory(string id, string label, CalibrationSet set)
    {
        var f = Path.Combine(Dir(id), $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{label}.json");
        SafeFile.WriteAllText(f, JsonSerializer.Serialize(set, Json.Options));
        return f;
    }

    public CalibrationSet? LoadFactory(string id) => Load(FactoryFile(id));

    /// <summary>Most recent "before" snapshot (the calibration as it was before the last change).</summary>
    public CalibrationSet? LoadLatestBefore(string id)
    {
        var dir = Dir(id);
        if (!Directory.Exists(dir)) return null;
        var f = Directory.GetFiles(dir, "*_before-*.json").OrderByDescending(x => x).FirstOrDefault();
        return f == null ? null : Load(f);
    }

    private static CalibrationSet? Load(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<CalibrationSet>(File.ReadAllText(file), Json.Options) : null; }
        catch { return null; }
    }
}
