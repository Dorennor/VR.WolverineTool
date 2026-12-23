using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Storage;

namespace VR.WolverineTool.Interfaces
{
    /// <summary>
    /// Files are the source of truth:
    ///   profiles\library\&lt;Name&gt;.json   one file per profile
    ///   profiles\slots.json              which library profile belongs to slot 1..4
    ///   profiles\snapshots\*.json        controller state captured on connect and before every write
    ///   profiles\settings.json           custom colors
    ///   profiles\pending-write.json      write journal
    /// </summary>
    public interface IProfileStore
    {
        string Root { get; }

        string LibraryDir { get; }

        /// <summary>All readable profiles, sorted by name. Broken files are skipped and never deleted.</summary>
        List<Profile> LoadAll();

        void Save(Profile profile);

        /// <summary>Moves the file to profiles\deleted, just in case.</summary>
        void Delete(Profile profile);

        /// <summary>Custom static colors ("#RRGGBB"), shared by all profiles like in Razer's app.</summary>
        List<string> LoadCustomColors();

        void SaveCustomColors(IEnumerable<string> colors);

        /// <summary>
        /// Written right before writing to the controller, deleted when the write finished.
        /// If it still exists on the next start, the previous write was interrupted (crash, Alt+F4, BSOD...).
        /// </summary>
        void BeginWriteJournal(IEnumerable<WriteJournalEntry> slots, string? snapshotFile);

        void EndWriteJournal();

        /// <summary>Null when no write was interrupted; an empty entry list when the journal is unreadable.</summary>
        WriteJournal? ReadWriteJournal();

        /// <summary>Slot 1..4 → profile id (null = not assigned).</summary>
        Dictionary<int, string?> LoadSlots();

        void SaveSlots(Dictionary<int, string?> slots);

        /// <summary>Returns the snapshot file.</summary>
        string SaveSnapshot(string label, IEnumerable<SnapshotSlot> slots);

        /// <summary>
        /// Import from the razer-backup.ps1 output folder (onboard-slots.json + cloud-profiles.json).
        /// Profiles with a name that already exists in <paramref name="existing"/> are skipped; imported ones are added to it.
        /// </summary>
        RazerImportResult ImportRazerBackup(string backupDir, List<Profile> existing);

        /// <summary>Newest folder produced by razer-backup.ps1, if any.</summary>
        string? FindLatestRazerBackup();
    }
}