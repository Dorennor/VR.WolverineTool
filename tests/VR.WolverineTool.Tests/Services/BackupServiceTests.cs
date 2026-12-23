using System.IO;
using System.IO.Compression;

using VR.WolverineTool.Models;
using VR.WolverineTool.Services;
using VR.WolverineTool.Tests.Helpers;

namespace VR.WolverineTool.Tests.Services
{
    [TestFixture]
    public class BackupServiceTests
    {
        private TestEnvironment environment = null!;
        private ProfileStore store = null!;
        private BackupService backup = null!;

        [SetUp]
        public void SetUp()
        {
            this.environment = new TestEnvironment();
            this.store = new ProfileStore(this.environment.Paths);
            this.backup = new BackupService(this.environment.Paths, this.environment.Settings, this.environment.Log);
            this.store.Save(new Profile { Name = "Elden Ring" });
        }

        [TearDown]
        public void TearDown()
        {
            this.environment.Dispose();
        }

        [Test]
        public void DataFingerprint_IgnoresSnapshotsButSeesProfileChanges()
        {
            var before = this.backup.DataFingerprint();
            this.store.SaveSnapshot("on-connect", []);
            var afterSnapshot = this.backup.DataFingerprint();
            this.store.Save(new Profile { Name = "Sekiro" });

            Assert.Multiple(() =>
            {
                Assert.That(afterSnapshot, Is.EqualTo(before));
                Assert.That(this.backup.DataFingerprint(), Is.Not.EqualTo(before));
            });
        }

        [Test]
        public void BackupNow_ZipsProfilesAndRemembersTheFingerprint()
        {
            var zip = this.backup.BackupNow();

            using var archive = ZipFile.OpenRead(zip);

            Assert.Multiple(() =>
            {
                Assert.That(archive.Entries.Select(e => e.FullName.Replace('\\', '/')), Does.Contain("profiles/library/Elden Ring.json"));
                Assert.That(archive.Entries.Select(e => e.FullName), Does.Contain("backup-info.json"));
                Assert.That(this.environment.Settings.Current.LastBackupHash, Is.EqualTo(this.backup.DataFingerprint()));
                Assert.That(this.environment.Settings.Current.LastBackupAt, Is.Not.Null);
            });
        }

        [Test]
        public void BackupNow_TwiceInOneSecond_KeepsBothZips()
        {
            var first = this.backup.BackupNow();
            var second = this.backup.BackupNow();

            Assert.Multiple(() =>
            {
                Assert.That(second, Is.Not.EqualTo(first));
                Assert.That(File.Exists(first), Is.True);
                Assert.That(File.Exists(second), Is.True);
            });
        }

        [Test]
        public void PruneBackups_KeepsTheNewest()
        {
            var dir = Path.Combine(this.environment.Root, "zips");
            Directory.CreateDirectory(dir);

            string[] days = ["01", "02", "03", "04"];
            string[] expected = ["WolverineTool-backup-2026-01-01_00-00-00.zip", "WolverineTool-backup-2026-01-02_00-00-00.zip"];

            foreach (var day in days)
                File.WriteAllText(Path.Combine(dir, $"WolverineTool-backup-2026-01-{day}_00-00-00.zip"), string.Empty);

            File.WriteAllText(Path.Combine(dir, "unrelated.zip"), string.Empty);

            var deleted = this.backup.PruneBackups(dir, 2);

            Assert.Multiple(() =>
            {
                Assert.That(deleted, Is.EquivalentTo(expected));
                Assert.That(File.Exists(Path.Combine(dir, "unrelated.zip")), Is.True);
            });
        }

        [Test]
        public void AutoBackupIfDue_Off_DoesNothing()
        {
            Assert.That(this.backup.AutoBackupIfDue(), Is.Null);
        }

        [Test]
        public void AutoBackupIfDue_NothingChanged_IsSkipped()
        {
            var settings = this.environment.Settings.Current;
            settings.AutoBackup = true;
            settings.AutoBackupDays = 1;
            this.backup.BackupNow();
            settings.LastBackupAt = DateTime.Now.AddDays(-2);

            Assert.That(this.backup.AutoBackupIfDue(), Is.Null);

            this.store.Save(new Profile { Name = "Sekiro" });

            Assert.That(this.backup.AutoBackupIfDue(), Is.Not.Null);
        }

        [Test]
        public void RestoreBackup_ReplacesProfilesAndKeepsASafetyCopy()
        {
            var zip = this.backup.BackupNow();
            this.store.Save(new Profile { Name = "Added later" });

            string[] expected = ["Elden Ring"];

            var safety = this.backup.RestoreBackup(zip);

            Assert.Multiple(() =>
            {
                Assert.That(new ProfileStore(this.environment.Paths).LoadAll().Select(p => p.Name), Is.EqualTo(expected));
                Assert.That(File.Exists(Path.Combine(safety, "library", "Added later.json")), Is.True);
            });
        }

        /// <summary>A profile still open elsewhere blocks the switch; the profiles must all still be there afterwards.</summary>
        [Test]
        public void RestoreBackup_ProfilesInUse_ChangesNothing()
        {
            var zip = this.backup.BackupNow();
            var before = Directory.GetFiles(this.environment.Paths.ProfilesDir, "*", SearchOption.AllDirectories);

            using (File.Open(before[0], FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.Throws<IOException>(() => this.backup.RestoreBackup(zip));

            Assert.That(Directory.GetFiles(this.environment.Paths.ProfilesDir, "*", SearchOption.AllDirectories), Is.EqualTo(before));
        }

        [Test]
        public void RestoreBackup_NotOurZip_Throws()
        {
            var zip = Path.Combine(this.environment.Root, "other.zip");
            var source = Path.Combine(this.environment.Root, "other");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "a.txt"), "a");
            ZipFile.CreateFromDirectory(source, zip);

            Assert.Throws<InvalidDataException>(() => this.backup.RestoreBackup(zip));
        }
    }
}