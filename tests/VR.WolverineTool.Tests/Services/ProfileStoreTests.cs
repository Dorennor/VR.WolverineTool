using System.IO;

using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Storage;
using VR.WolverineTool.Services;
using VR.WolverineTool.Tests.Helpers;

namespace VR.WolverineTool.Tests.Services
{
    [TestFixture]
    public class ProfileStoreTests
    {
        private TestEnvironment environment = null!;
        private ProfileStore store = null!;

        [SetUp]
        public void SetUp()
        {
            this.environment = new TestEnvironment();
            this.store = new ProfileStore(this.environment.Paths);
        }

        [TearDown]
        public void TearDown()
        {
            this.environment.Dispose();
        }

        [Test]
        public void SaveAndLoad_RoundTripsTheProfile()
        {
            var profile = new Profile { Name = "Elden Ring", DeadzoneLeft = 11 };
            profile.Mapping[1].Target = "A";
            this.store.Save(profile);

            var loaded = new ProfileStore(this.environment.Paths).LoadAll().Single();

            Assert.Multiple(() =>
            {
                Assert.That(loaded.Id, Is.EqualTo(profile.Id));
                Assert.That(loaded.Name, Is.EqualTo("Elden Ring"));
                Assert.That(loaded.DeadzoneLeft, Is.EqualTo(11));
                Assert.That(loaded.GetMapping("M2"), Is.EqualTo("A"));
                Assert.That(loaded.DiffOnDevice(profile), Is.Empty);
            });
        }

        [Test]
        public void SaveAndLoad_KeepsKeyboardAndMediaKeys()
        {
            var profile = new Profile { Name = "Dark Souls" };
            profile.Mapping[0].Choice = MappingEntry.KeyChoice;
            profile.Mapping[0].Key = new KeyStroke(0, 0x16);
            profile.Mapping[1].Choice = MappingEntry.MediaChoice(0xCD);
            this.store.Save(profile.Clone());

            var loaded = new ProfileStore(this.environment.Paths).LoadAll().Single();

            Assert.Multiple(() =>
            {
                Assert.That(loaded.Mapping[0].Key, Is.EqualTo(new KeyStroke(0, 0x16)), "S");
                Assert.That(loaded.Mapping[0].Choice, Is.EqualTo(MappingEntry.KeyChoice));
                Assert.That(loaded.Mapping[1].MediaUsage, Is.EqualTo(0xCD));
            });
        }

        [Test]
        public void Save_Rename_ReplacesTheOldFile()
        {
            var profile = new Profile { Name = "Old" };
            this.store.Save(profile);
            profile.Name = "New";
            this.store.Save(profile);
            string[] expected = ["New.json"];

            Assert.That(Directory.GetFiles(this.store.LibraryDir).Select(Path.GetFileName), Is.EqualTo(expected));
        }

        [Test]
        public void Save_SameFileName_DoesNotOverwriteAnotherProfile()
        {
            this.store.Save(new Profile { Name = "A:B" });
            this.store.Save(new Profile { Name = "A?B" });

            Assert.That(new ProfileStore(this.environment.Paths).LoadAll(), Has.Count.EqualTo(2));
        }

        [Test]
        public void LoadAll_SkipsBrokenFilesAndFixesDuplicateIds()
        {
            var profile = new Profile { Name = "One" };
            this.store.Save(profile);
            File.Copy(Path.Combine(this.store.LibraryDir, "One.json"), Path.Combine(this.store.LibraryDir, "Two.json"));
            File.WriteAllText(Path.Combine(this.store.LibraryDir, "Broken.json"), "{ not json");

            var all = this.store.LoadAll();

            Assert.Multiple(() =>
            {
                Assert.That(all, Has.Count.EqualTo(2));
                Assert.That(all.Select(p => p.Id).Distinct().Count(), Is.EqualTo(2));
                Assert.That(File.Exists(Path.Combine(this.store.LibraryDir, "Broken.json")), Is.True);
            });
        }

        [Test]
        public void Delete_MovesTheFileToDeleted()
        {
            var profile = new Profile { Name = "Gone" };
            this.store.Save(profile);

            this.store.Delete(profile);

            Assert.Multiple(() =>
            {
                Assert.That(Directory.GetFiles(this.store.LibraryDir), Is.Empty);
                Assert.That(Directory.GetFiles(Path.Combine(this.store.Root, "deleted")), Has.Length.EqualTo(1));
            });
        }

        [Test]
        public void Slots_RoundTripAndDefaultToUnassigned()
        {
            Assert.That(this.store.LoadSlots().Values, Is.All.Null);

            this.store.SaveSlots(new Dictionary<int, string?> { [1] = "a", [2] = null, [3] = "c", [4] = null });

            var slots = this.store.LoadSlots();

            Assert.Multiple(() =>
            {
                Assert.That(slots[1], Is.EqualTo("a"));
                Assert.That(slots[2], Is.Null);
                Assert.That(slots[3], Is.EqualTo("c"));
            });
        }

        [Test]
        public void CustomColors_AreNormalizedAndInvalidOnesDropped()
        {
            this.store.SaveCustomColors(["#00ff00", "nope", "#123456"]);
            string[] expected = ["#00FF00", "#123456"];

            Assert.That(this.store.LoadCustomColors(), Is.EqualTo(expected));
        }

        [Test]
        public void WriteJournal_BeginReadEnd()
        {
            Assert.That(this.store.ReadWriteJournal(), Is.Null);

            this.store.BeginWriteJournal([new WriteJournalEntry(2, "id", "Name")], "snap.json");
            var journal = this.store.ReadWriteJournal();
            this.store.EndWriteJournal();

            Assert.Multiple(() =>
            {
                Assert.That(journal, Is.Not.Null);
                Assert.That(journal!.Snapshot, Is.EqualTo("snap.json"));
                Assert.That(journal.Slots.Single().Slot, Is.EqualTo(2));
                Assert.That(this.store.ReadWriteJournal(), Is.Null);
            });
        }

        [Test]
        public void WriteJournal_TornFile_StillReportsAnInterruptedWrite()
        {
            this.store.BeginWriteJournal([], null);
            File.WriteAllText(Path.Combine(this.store.Root, "pending-write.json"), "{ torn");

            Assert.That(this.store.ReadWriteJournal()?.Slots, Is.Empty);
        }

        [Test]
        public void SaveSnapshot_WritesAFileWithTheLabel()
        {
            var file = this.store.SaveSnapshot("before-write", [new SnapshotSlot(1, "Name", new Profile())]);

            Assert.Multiple(() =>
            {
                Assert.That(File.Exists(file), Is.True);
                Assert.That(Path.GetFileName(file), Does.EndWith("_before-write.json"));
            });
        }

        [Test]
        public void ImportRazerBackup_ImportsSlotsAndCloudProfilesOnce()
        {
            var backup = Path.Combine(this.environment.Root, "razer");
            Directory.CreateDirectory(backup);
            File.WriteAllText(Path.Combine(backup, "onboard-slots.json"), """
                {
                  "slot1": { "name": "Elden Ring", "payload": { "vibrationHaptics": 2 } },
                  "slot2": { "name": "Bloodborne", "payload": {} }
                }
                """);
            File.WriteAllText(Path.Combine(backup, "cloud-profiles.json"), """
                {
                  "profiles": {
                    "value": [
                      { "profile_name": "Sekiro", "payload": {} },
                      { "profile_name": "Fixed", "payload": { "fixed": true } },
                      { "profile_name": "elden ring", "payload": {} }
                    ],
                    "Count": 3
                  }
                }
                """);
            var existing = new List<Profile>();

            var result = this.store.ImportRazerBackup(backup, existing);
            var again = this.store.ImportRazerBackup(backup, existing);

            Assert.Multiple(() =>
            {
                Assert.That(result.Imported, Is.EqualTo(3));
                Assert.That(result.Skipped, Is.EqualTo(1));
                Assert.That(result.SlotNames[2], Is.EqualTo("Bloodborne"));
                Assert.That(existing.Single(p => p.Name == "Elden Ring").VibrationLevel, Is.EqualTo(2));
                Assert.That(again.Imported, Is.Zero);
                Assert.That(this.store.LoadAll(), Has.Count.EqualTo(3));
            });
        }
    }
}