using System.IO;

using WolverineTool.Services;
using WolverineTool.Tests.Helpers;

namespace WolverineTool.Tests.Services
{
    [TestFixture]
    public class DataMoveServiceTests
    {
        private TestEnvironment environment = null!;
        private DataMoveService service = null!;
        private string oldDir = null!;
        private string newDir = null!;

        [SetUp]
        public void SetUp()
        {
            this.environment = new TestEnvironment();
            this.service = new DataMoveService(this.environment.Paths, this.environment.Log);
            this.oldDir = Path.Combine(this.environment.Root, "old");
            this.newDir = Path.Combine(this.environment.Root, "new");
            Write(this.oldDir, @"profiles\library\A.json", "{}");
            Write(this.oldDir, @"logs\app.log", "line");
            Write(this.oldDir, "session.json", "{}");
            Write(this.oldDir, "not-ours.txt", "keep");
        }

        [TearDown]
        public void TearDown()
        {
            this.environment.Dispose();
        }

        [Test]
        public void CopyAndVerify_CopiesOnlyOwnFiles()
        {
            var error = this.service.CopyAndVerify(this.oldDir, this.newDir);

            Assert.Multiple(() =>
            {
                Assert.That(error, Is.Null);
                Assert.That(File.Exists(Path.Combine(this.newDir, @"profiles\library\A.json")), Is.True);
                Assert.That(File.Exists(Path.Combine(this.newDir, "session.json")), Is.True);
                Assert.That(File.Exists(Path.Combine(this.newDir, "not-ours.txt")), Is.False);
                Assert.That(File.Exists(Path.Combine(this.newDir, "move-cleanup.json")), Is.True);
            });
        }

        [Test]
        public void RunPendingCleanup_AfterRestart_RemovesTheVerifiedOldCopy()
        {
            this.service.CopyAndVerify(this.oldDir, this.newDir);
            this.environment.Settings.Current.DataDir = this.newDir;

            this.service.RunPendingCleanup();

            Assert.Multiple(() =>
            {
                Assert.That(Directory.Exists(Path.Combine(this.oldDir, "profiles")), Is.False);
                Assert.That(File.Exists(Path.Combine(this.oldDir, "session.json")), Is.False);
                Assert.That(File.Exists(Path.Combine(this.oldDir, "not-ours.txt")), Is.True);
                Assert.That(File.Exists(Path.Combine(this.newDir, "move-cleanup.json")), Is.False);
            });
        }

        [Test]
        public void RunPendingCleanup_ChangedCopy_KeepsTheOldFile()
        {
            this.service.CopyAndVerify(this.oldDir, this.newDir);
            this.environment.Settings.Current.DataDir = this.newDir;
            File.WriteAllText(Path.Combine(this.newDir, @"profiles\library\A.json"), "{ \"changed\": true }");

            this.service.RunPendingCleanup();

            Assert.That(File.Exists(Path.Combine(this.oldDir, @"profiles\library\A.json")), Is.True);
        }

        [Test]
        public void MigrateLegacyData_CopiesProfilesOnlyWhenThereAreNone()
        {
            Write(this.environment.Locations.LegacyProjectRoot, @"profiles\library\Legacy.json", "{}");

            this.service.MigrateLegacyData();

            Assert.That(File.Exists(Path.Combine(this.environment.Paths.ProfilesDir, "library", "Legacy.json")), Is.True);
        }

        private static void Write(string root, string relative, string text)
        {
            var file = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
    }
}