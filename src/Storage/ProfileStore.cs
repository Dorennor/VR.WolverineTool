using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using WolverineTool.Model;

namespace WolverineTool.Storage;

/// <summary>
/// Files are the source of truth:
///   profiles\library\&lt;Name&gt;.json   one file per profile
///   profiles\slots.json              which library profile belongs to slot 1..4
///   profiles\snapshots\*.json        controller state captured before every write
/// </summary>
public sealed class ProfileStore
{
    public string Root { get; }
    public string LibraryDir => Path.Combine(Root, "library");
    public string SnapshotsDir => Path.Combine(Root, "snapshots");
    private string SlotsFile => Path.Combine(Root, "slots.json");

    private readonly Dictionary<string, string> _fileById = new();

    public ProfileStore(string root)
    {
        Root = root;
        Directory.CreateDirectory(LibraryDir);
        Directory.CreateDirectory(SnapshotsDir);
    }

    public List<Profile> LoadAll()
    {
        _fileById.Clear();
        var list = new List<Profile>();
        foreach (var f in Directory.GetFiles(LibraryDir, "*.json"))
        {
            try
            {
                var p = JsonSerializer.Deserialize<Profile>(File.ReadAllText(f), Json.Options);
                if (p == null) continue;
                p.HookChildren();
                if (_fileById.ContainsKey(p.Id)) p.Id = Guid.NewGuid().ToString("N")[..12];
                _fileById[p.Id] = f;
                list.Add(p);
            }
            catch { /* skip broken file, never delete it */ }
        }
        return list.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string SafeFileName(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var s = new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
        return s.Length == 0 ? "profile" : s;
    }

    public void Save(Profile p)
    {
        p.Modified = DateTime.Now;
        var wanted = Path.Combine(LibraryDir, SafeFileName(p.Name) + ".json");
        _fileById.TryGetValue(p.Id, out var existing);

        // avoid clobbering a different profile that has the same name
        if (!string.Equals(existing, wanted, StringComparison.OrdinalIgnoreCase) && File.Exists(wanted))
            wanted = Path.Combine(LibraryDir, $"{SafeFileName(p.Name)} ({p.Id[..4]}).json");

        SafeFile.WriteAllText(wanted, JsonSerializer.Serialize(p, Json.Options));
        if (existing != null && !string.Equals(existing, wanted, StringComparison.OrdinalIgnoreCase) && File.Exists(existing))
            File.Delete(existing);
        _fileById[p.Id] = wanted;
    }

    public void Delete(Profile p)
    {
        if (_fileById.TryGetValue(p.Id, out var f) && File.Exists(f))
        {
            // keep a copy, just in case
            var trash = Path.Combine(Root, "deleted");
            Directory.CreateDirectory(trash);
            File.Move(f, Path.Combine(trash, $"{Path.GetFileNameWithoutExtension(f)}_{DateTime.Now:yyyyMMdd_HHmmss}.json"), true);
        }
        _fileById.Remove(p.Id);
    }

    // ---------------------------------------------------------------- settings

    private string SettingsFile => Path.Combine(Root, "settings.json");

    /// <summary>Custom static colors ("#RRGGBB"), shared by all profiles like in Razer's app.</summary>
    public List<string> LoadCustomColors()
    {
        try
        {
            if (File.Exists(SettingsFile) &&
                JsonNode.Parse(File.ReadAllText(SettingsFile))?["customColors"] is JsonArray a)
                return a.Select(x => x?.GetValue<string>() ?? "").Where(Catalog.IsHexColor)
                        .Select(x => "#" + x.Trim().TrimStart('#').ToUpperInvariant()).Take(Catalog.MaxCustomColors).ToList();
        }
        catch { }
        return new List<string>();
    }

    public void SaveCustomColors(IEnumerable<string> colors)
    {
        JsonObject o;
        try { o = File.Exists(SettingsFile) ? JsonNode.Parse(File.ReadAllText(SettingsFile))!.AsObject() : new JsonObject(); }
        catch { o = new JsonObject(); }
        o["customColors"] = new JsonArray(colors.Select(c => (JsonNode?)JsonValue.Create(c)).ToArray());
        SafeFile.WriteAllText(SettingsFile, o.ToJsonString(Json.Options));
    }

    // ---------------------------------------------------------------- write journal

    private string JournalFile => Path.Combine(Root, "pending-write.json");

    /// <summary>Written right before writing to the controller, deleted when the write finished.
    /// If it still exists on the next start, the previous write was interrupted (crash, Alt+F4, BSOD...).</summary>
    public void BeginWriteJournal(IEnumerable<(int Slot, string ProfileId, string ProfileName)> jobs, string? snapshotFile)
    {
        var o = new JsonObject
        {
            ["startedAt"] = DateTime.Now.ToString("o"),
            ["snapshot"] = snapshotFile,
            ["slots"] = new JsonArray(jobs.Select(j => (JsonNode?)new JsonObject
            {
                ["slot"] = j.Slot, ["profileId"] = j.ProfileId, ["profileName"] = j.ProfileName,
            }).ToArray()),
        };
        SafeFile.WriteAllText(JournalFile, o.ToJsonString(Json.Options));
    }

    public void EndWriteJournal()
    {
        try { if (File.Exists(JournalFile)) File.Delete(JournalFile); } catch { }
    }

    public (DateTime StartedAt, List<(int Slot, string ProfileId, string ProfileName)> Slots)? ReadWriteJournal()
    {
        try
        {
            if (!File.Exists(JournalFile)) return null;
            var o = JsonNode.Parse(File.ReadAllText(JournalFile))!;
            var list = new List<(int, string, string)>();
            foreach (var s in o["slots"]!.AsArray())
                list.Add((s!["slot"]!.GetValue<int>(), s["profileId"]!.GetValue<string>(), s["profileName"]?.GetValue<string>() ?? ""));
            return (DateTime.Parse(o["startedAt"]!.GetValue<string>()), list);
        }
        catch { return (DateTime.MinValue, new()); }
    }

    // ---------------------------------------------------------------- slots

    public Dictionary<int, string?> LoadSlots()
    {
        var d = new Dictionary<int, string?> { [1] = null, [2] = null, [3] = null, [4] = null };
        try
        {
            if (File.Exists(SlotsFile))
                foreach (var (k, v) in JsonNode.Parse(File.ReadAllText(SlotsFile))!.AsObject())
                    if (int.TryParse(k, out var s) && s is >= 1 and <= 4) d[s] = v?.GetValue<string>();
        }
        catch { }
        return d;
    }

    public void SaveSlots(Dictionary<int, string?> slots)
    {
        var o = new JsonObject();
        foreach (var (k, v) in slots.OrderBy(x => x.Key)) o[k.ToString()] = v;
        SafeFile.WriteAllText(SlotsFile, o.ToJsonString(Json.Options));
    }

    public string SaveSnapshot(string label, IEnumerable<(int Slot, string? Name, Profile? Settings)> slots)
    {
        var o = new JsonObject { ["takenAt"] = DateTime.Now.ToString("o"), ["label"] = label };
        var arr = new JsonArray();
        foreach (var s in slots)
            arr.Add(new JsonObject
            {
                ["slot"] = s.Slot,
                ["name"] = s.Name,
                ["settings"] = s.Settings == null ? null : JsonSerializer.SerializeToNode(s.Settings, Json.Options),
            });
        o["slots"] = arr;
        var f = Path.Combine(SnapshotsDir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{label}.json");
        SafeFile.WriteAllText(f, o.ToJsonString(Json.Options));
        return f;
    }

    // ---------------------------------------------------------------- import

    /// <summary>
    /// Import from the razer-backup.ps1 output folder (onboard-slots.json + cloud-profiles.json).
    /// Profiles with a name that already exists in the library are skipped.
    /// Returns (imported, skipped, slot assignment by name).
    /// </summary>
    public (int Imported, int Skipped, Dictionary<int, string> SlotNames) ImportRazerBackup(string backupDir, List<Profile> existing)
    {
        int imported = 0, skipped = 0;
        var slotNames = new Dictionary<int, string>();
        var names = new HashSet<string>(existing.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);

        void Add(Profile p)
        {
            if (string.IsNullOrWhiteSpace(p.Name) || names.Contains(p.Name)) { skipped++; return; }
            names.Add(p.Name);
            Save(p);
            existing.Add(p);
            imported++;
        }

        var slotsFile = Path.Combine(backupDir, "onboard-slots.json");
        if (File.Exists(slotsFile))
        {
            var o = JsonNode.Parse(File.ReadAllText(slotsFile))!.AsObject();
            foreach (var (k, v) in o)
            {
                if (v == null || !int.TryParse(k.Replace("slot", ""), out var s)) continue;
                var name = v["name"]?.GetValue<string>() ?? $"Slot {s}";
                var p = Profile.FromRazerPayload(name, v["payload"], $"Razer on-board slot {s}");
                slotNames[s] = p.Name;
                Add(p);
            }
        }

        var cloudFile = Path.Combine(backupDir, "cloud-profiles.json");
        if (File.Exists(cloudFile))
        {
            var o = JsonNode.Parse(File.ReadAllText(cloudFile))!;
            // PowerShell 5 may serialize arrays as {"value":[...],"Count":n}
            var profilesNode = o["profiles"];
            if (profilesNode is JsonObject wrapped && wrapped["value"] is JsonArray inner) profilesNode = inner;
            foreach (var cp in profilesNode as JsonArray ?? new JsonArray())
            {
                if (cp == null) continue;
                if (cp["payload"]?["fixed"]?.GetValue<bool>() == true) continue; // fixed slots come from onboard-slots.json
                var p = Profile.FromRazerPayload(cp["profile_name"]?.GetValue<string>() ?? "", cp["payload"], "Razer cloud");
                Add(p);
            }
        }
        return (imported, skipped, slotNames);
    }

    /// <summary>Newest folder produced by razer-backup.ps1, if any.</summary>
    public static string? FindLatestRazerBackup()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "RazerBackup", "backups");
        if (!Directory.Exists(dir)) return null;
        return Directory.GetDirectories(dir).OrderByDescending(d => d).FirstOrDefault(d => File.Exists(Path.Combine(d, "onboard-slots.json")));
    }
}
