using System.IO;

using VR.WolverineTool.Models.Calibration;
using VR.WolverineTool.Services;
using VR.WolverineTool.Tests.Helpers;

namespace VR.WolverineTool.Tests.Services
{
    [TestFixture]
    public class CalibrationStoreTests
    {
        private const string Controller = "PM2345-H12-0001";

        private static readonly CalibrationSet Plausible = new(
            new StickCal(800, 2048, 3300, 800, 2048, 3300),
            new StickCal(810, 2050, 3290, 790, 2040, 3310),
            new TriggerCal(3700, 160),
            new TriggerCal(3690, 170));

        private TestEnvironment environment = null!;
        private CalibrationStore store = null!;

        [SetUp]
        public void SetUp()
        {
            this.environment = new TestEnvironment();
            this.store = new CalibrationStore(this.environment.Paths);
        }

        [TearDown]
        public void TearDown()
        {
            this.environment.Dispose();
        }

        [Test]
        public void SaveFactoryIfMissing_WritesOnlyOnce()
        {
            var changed = Plausible with { LeftTrigger = new TriggerCal(3000, 500) };

            Assert.Multiple(() =>
            {
                Assert.That(this.store.SaveFactoryIfMissing(Controller, Plausible), Is.True);
                Assert.That(this.store.SaveFactoryIfMissing(Controller, changed), Is.False);
                Assert.That(this.store.LoadFactory(Controller), Is.EqualTo(Plausible));
            });
        }

        [Test]
        public void SaveFactoryIfMissing_RejectsImplausibleSticks()
        {
            var broken = Plausible with { LeftStick = new StickCal(0, 0, 0, 0, 0, 0) };

            Assert.Multiple(() =>
            {
                Assert.That(this.store.SaveFactoryIfMissing(Controller, broken), Is.False);
                Assert.That(File.Exists(this.store.FactoryFile(Controller)), Is.False);
            });
        }

        [Test]
        public void LoadLatestBefore_TakesTheNewestBeforeFile()
        {
            var older = this.store.SaveHistory(Controller, "before-sticks", Plausible);
            var newer = Plausible with { RightTrigger = new TriggerCal(3500, 300) };
            File.Move(older, Path.Combine(Path.GetDirectoryName(older)!, "2000-01-01_00-00-00_before-sticks.json"));
            this.store.SaveHistory(Controller, "before-triggers", newer);
            this.store.SaveHistory(Controller, "after-triggers", Plausible);

            Assert.That(this.store.LoadLatestBefore(Controller), Is.EqualTo(newer));
        }

        [Test]
        public void LoadLatestBefore_NothingSaved_IsNull()
        {
            Assert.That(this.store.LoadLatestBefore(Controller), Is.Null);
        }
    }
}