using System.IO;

using VR.WolverineTool.Models.Settings;
using VR.WolverineTool.Services;
using VR.WolverineTool.Tests.Helpers;

namespace VR.WolverineTool.Tests.Services
{
    [TestFixture]
    public class SettingsServiceTests
    {
        private TestEnvironment environment = null!;

        [SetUp]
        public void SetUp()
        {
            this.environment = new TestEnvironment();
            Directory.CreateDirectory(this.environment.Locations.DefaultDataDir);
        }

        [TearDown]
        public void TearDown()
        {
            this.environment.Dispose();
        }

        [Test]
        public void SaveAndLoad_RoundTrips()
        {
            this.environment.Settings.Current.Language = "uk";
            this.environment.Settings.Current.BackupKeepCount = 9;
            this.environment.Settings.Save();

            var loaded = new SettingsService(this.environment.Locations);
            loaded.Load();

            Assert.Multiple(() =>
            {
                Assert.That(loaded.Current.Language, Is.EqualTo("uk"));
                Assert.That(loaded.Current.BackupKeepCount, Is.EqualTo(9));
            });
        }

        [Test]
        public void Load_UnreadableFile_IsKeptAside()
        {
            File.WriteAllText(this.environment.Locations.ConfigFile, "{ broken");

            var loaded = new SettingsService(this.environment.Locations);
            loaded.Load();
            loaded.Save();

            Assert.That(File.ReadAllText(this.environment.Locations.ConfigFile + ".damaged"), Is.EqualTo("{ broken"));
        }

        [Test]
        public void Load_ClampsHandEditedValues()
        {
            File.WriteAllText(this.environment.Locations.ConfigFile, """{ "logRetentionDays": 0, "autoBackupDays": 5000, "backupKeepCount": -4, "knownFirmware": null }""");

            this.environment.Settings.Load();
            var current = this.environment.Settings.Current;

            Assert.Multiple(() =>
            {
                Assert.That(current.LogRetentionDays, Is.EqualTo(1));
                Assert.That(current.AutoBackupDays, Is.EqualTo(AppSettings.MaxAutoBackupDays));
                Assert.That(current.BackupKeepCount, Is.Zero);
                Assert.That(current.KnownFirmware, Is.Not.Null);
            });
        }

        [Test]
        public void Load_BrokenFile_FallsBackToDefaults()
        {
            File.WriteAllText(this.environment.Locations.ConfigFile, "{ broken");

            this.environment.Settings.Load();

            Assert.That(this.environment.Settings.Current.LogRetentionDays, Is.EqualTo(7));
        }

        [Test]
        public void LastSeenFirmware_IsTheNewestKnownRecord()
        {
            var current = this.environment.Settings.Current;
            current.KnownFirmware["a"] = new FirmwareRecord { Controller = "1.0.0.0", SeenAt = new DateTime(2026, 1, 1) };
            current.KnownFirmware["b"] = new FirmwareRecord { Controller = "2.0.0.0", SeenAt = new DateTime(2026, 6, 1) };

            Assert.That(current.LastSeenFirmware()?.Controller, Is.EqualTo("2.0.0.0"));
        }
    }
}