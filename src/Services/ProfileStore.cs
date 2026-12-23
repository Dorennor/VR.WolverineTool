using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Storage;

namespace VR.WolverineTool.Services
{
    public class ProfileStore : IProfileStore
    {
        private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

        private readonly Dictionary<string, string> fileById = [];

        public ProfileStore(IAppPaths paths)
        {
            this.Root = paths.ProfilesDir;
            Directory.CreateDirectory(this.LibraryDir);
            Directory.CreateDirectory(this.SnapshotsDir);
        }

        public string Root { get; }

        public string LibraryDir => Path.Combine(this.Root, "library");

        private string SnapshotsDir => Path.Combine(this.Root, "snapshots");

        private string SlotsFile => Path.Combine(this.Root, "slots.json");

        private string SettingsFile => Path.Combine(this.Root, "settings.json");

        private string JournalFile => Path.Combine(this.Root, "pending-write.json");

        public List<Profile> LoadAll()
        {
            this.fileById.Clear();
            var list = new List<Profile>();

            foreach (var file in Directory.GetFiles(this.LibraryDir, "*.json"))
            {
                var profile = ReadProfile(file);

                if (profile == null)
                    continue;

                if (this.fileById.ContainsKey(profile.Id))
                    profile.Id = Profile.NewId();

                this.fileById[profile.Id] = file;
                list.Add(profile);
            }

            return [.. list.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
        }

        public void Save(Profile profile)
        {
            profile.Modified = DateTime.Now;
            var wanted = Path.Combine(this.LibraryDir, SafeFileName(profile.Name) + ".json");
            this.fileById.TryGetValue(profile.Id, out var existing);

            // Avoid clobbering a different profile that has the same name.
            if (!string.Equals(existing, wanted, StringComparison.OrdinalIgnoreCase) && File.Exists(wanted))
                wanted = Path.Combine(this.LibraryDir, $"{SafeFileName(profile.Name)} ({profile.Id[..4]}).json");

            SafeFile.WriteAllText(wanted, JsonSerializer.Serialize(profile, JsonDefaults.Options));

            if (existing != null && !string.Equals(existing, wanted, StringComparison.OrdinalIgnoreCase) && File.Exists(existing))
                File.Delete(existing);

            this.fileById[profile.Id] = wanted;
        }

        public void Delete(Profile profile)
        {
            if (this.fileById.TryGetValue(profile.Id, out var file) && File.Exists(file))
            {
                var trash = Path.Combine(this.Root, "deleted");
                Directory.CreateDirectory(trash);
                File.Move(file, Path.Combine(trash, $"{Path.GetFileNameWithoutExtension(file)}_{DateTime.Now:yyyyMMdd_HHmmss}.json"), true);
            }

            this.fileById.Remove(profile.Id);
        }

        public List<string> LoadCustomColors()
        {
            try
            {
                if (File.Exists(this.SettingsFile) && JsonNode.Parse(File.ReadAllText(this.SettingsFile))?["customColors"] is JsonArray colors)
                {
                    return [.. colors
                        .Select(x => x?.GetValue<string>() ?? string.Empty)
                        .Where(Catalog.IsHexColor)
                        .Select(Catalog.NormalizeHexColor)
                        .Take(Catalog.MaxCustomColors)];
                }
            }
            catch (Exception)
            {
                // A broken settings.json means no custom colors, not a broken app.
            }

            return [];
        }

        public void SaveCustomColors(IEnumerable<string> colors)
        {
            var settings = this.ReadSettingsObject();
            settings["customColors"] = new JsonArray([.. colors.Select(c => (JsonNode?)JsonValue.Create(c))]);
            SafeFile.WriteAllText(this.SettingsFile, settings.ToJsonString(JsonDefaults.Options));
        }

        public void BeginWriteJournal(IEnumerable<WriteJournalEntry> slots, string? snapshotFile)
        {
            var journal = new WriteJournal(DateTime.Now, snapshotFile, [.. slots]);
            SafeFile.WriteAllText(this.JournalFile, JsonSerializer.Serialize(journal, JsonDefaults.Options));
        }

        public void EndWriteJournal()
        {
            try
            {
                if (File.Exists(this.JournalFile))
                    File.Delete(this.JournalFile);
            }
            catch (Exception)
            {
                // Left behind, it is offered again on the next start; the user can decline there.
            }
        }

        public WriteJournal? ReadWriteJournal()
        {
            if (!File.Exists(this.JournalFile))
                return null;

            try
            {
                var journal = JsonSerializer.Deserialize<WriteJournal>(File.ReadAllText(this.JournalFile), JsonDefaults.Options);

                if (journal?.Slots != null)
                    return journal;
            }
            catch (Exception)
            {
                // Torn by the very crash it was meant to report: handled like an empty journal below.
            }

            return new WriteJournal(DateTime.MinValue, null, []);
        }

        public Dictionary<int, string?> LoadSlots()
        {
            var slots = new Dictionary<int, string?>();

            for (var slot = 1; slot <= Catalog.SlotCount; slot++)
                slots[slot] = null;

            try
            {
                if (!File.Exists(this.SlotsFile))
                    return slots;

                foreach (var (key, value) in JsonNode.Parse(File.ReadAllText(this.SlotsFile))!.AsObject())
                {
                    if (int.TryParse(key, out var slot) && slot is >= 1 and <= Catalog.SlotCount)
                        slots[slot] = value?.GetValue<string>();
                }
            }
            catch (Exception)
            {
                // Unreadable assignments: every slot starts unassigned; the profiles themselves are untouched.
            }

            return slots;
        }

        public void SaveSlots(Dictionary<int, string?> slots)
        {
            var json = new JsonObject();

            foreach (var (slot, id) in slots.OrderBy(x => x.Key))
                json[slot.ToString()] = id;

            SafeFile.WriteAllText(this.SlotsFile, json.ToJsonString(JsonDefaults.Options));
        }

        public string SaveSnapshot(string label, IEnumerable<SnapshotSlot> slots)
        {
            var snapshot = new SlotSnapshot(DateTime.Now, label, [.. slots]);
            var file = Path.Combine(this.SnapshotsDir, $"{snapshot.TakenAt:yyyy-MM-dd_HH-mm-ss}_{label}.json");
            SafeFile.WriteAllText(file, JsonSerializer.Serialize(snapshot, JsonDefaults.Options));

            return file;
        }

        public RazerImportResult ImportRazerBackup(string backupDir, List<Profile> existing)
        {
            var imported = 0;
            var skipped = 0;
            var slotNames = new Dictionary<int, string>();
            var names = new HashSet<string>(existing.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);

            foreach (var (slot, profile) in ReadOnboardSlots(backupDir))
            {
                slotNames[slot] = profile.Name;

                if (this.TryImport(profile, names, existing))
                    imported++;
                else
                    skipped++;
            }

            foreach (var profile in ReadCloudProfiles(backupDir))
            {
                if (this.TryImport(profile, names, existing))
                    imported++;
                else
                    skipped++;
            }

            return new RazerImportResult(imported, skipped, slotNames);
        }

        public string? FindLatestRazerBackup()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "RazerBackup", "backups");

            if (!Directory.Exists(dir))
                return null;

            return Directory.GetDirectories(dir).OrderByDescending(d => d).FirstOrDefault(d => File.Exists(Path.Combine(d, "onboard-slots.json")));
        }

        private static Profile? ReadProfile(string file)
        {
            try
            {
                var profile = JsonSerializer.Deserialize<Profile>(File.ReadAllText(file), JsonDefaults.Options);
                profile?.HookChildren();

                return profile;
            }
            catch (Exception)
            {
                // A broken file is skipped and never deleted: the user may still repair it by hand.
                return null;
            }
        }

        private static string SafeFileName(string name)
        {
            var safe = new string([.. name.Select(ReplaceInvalidChar)]).Trim();

            if (safe.Length == 0)
                return "profile";

            return safe;
        }

        private static char ReplaceInvalidChar(char ch)
        {
            if (InvalidFileNameChars.Contains(ch))
                return '_';

            return ch;
        }

        private static IEnumerable<(int Slot, Profile Profile)> ReadOnboardSlots(string backupDir)
        {
            var file = Path.Combine(backupDir, "onboard-slots.json");

            if (!File.Exists(file))
                yield break;

            foreach (var (key, value) in JsonNode.Parse(File.ReadAllText(file))!.AsObject())
            {
                if (value == null || !int.TryParse(key.Replace("slot", string.Empty), out var slot))
                    continue;

                var name = value["name"]?.GetValue<string>() ?? $"Slot {slot}";

                yield return (slot, RazerPayload.ToProfile(name, value["payload"], $"Razer on-board slot {slot}"));
            }
        }

        private static IEnumerable<Profile> ReadCloudProfiles(string backupDir)
        {
            var file = Path.Combine(backupDir, "cloud-profiles.json");

            if (!File.Exists(file))
                yield break;

            var profiles = JsonNode.Parse(File.ReadAllText(file))!["profiles"];

            // PowerShell 5 may serialize arrays as {"value":[...],"Count":n}.
            if (profiles is JsonObject wrapped && wrapped["value"] is JsonArray inner)
                profiles = inner;

            if (profiles is not JsonArray list)
                yield break;

            foreach (var cloud in list)
            {
                // Fixed slots come from onboard-slots.json.
                if (cloud == null || cloud["payload"]?["fixed"]?.GetValue<bool>() == true)
                    continue;

                yield return RazerPayload.ToProfile(cloud["profile_name"]?.GetValue<string>() ?? string.Empty, cloud["payload"], "Razer cloud");
            }
        }

        private bool TryImport(Profile profile, HashSet<string> names, List<Profile> existing)
        {
            if (string.IsNullOrWhiteSpace(profile.Name) || names.Contains(profile.Name))
                return false;

            names.Add(profile.Name);
            this.Save(profile);
            existing.Add(profile);

            return true;
        }

        private JsonObject ReadSettingsObject()
        {
            try
            {
                if (File.Exists(this.SettingsFile) && JsonNode.Parse(File.ReadAllText(this.SettingsFile)) is JsonObject settings)
                    return settings;
            }
            catch (Exception)
            {
                // Rewritten from scratch below.
            }

            return [];
        }
    }
}