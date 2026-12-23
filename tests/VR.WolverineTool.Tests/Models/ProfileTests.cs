using VR.WolverineTool.Models;

namespace VR.WolverineTool.Tests.Models
{
    [TestFixture]
    public class ProfileTests
    {
        [Test]
        public void Sanitize_KeepsPrintableAsciiAndMaxLength()
        {
            Assert.Multiple(() =>
            {
                Assert.That(Profile.Sanitize("  Dark\tSouls™ III  "), Is.EqualTo("DarkSouls III"));
                Assert.That(Profile.Sanitize(new string('a', 40)), Has.Length.EqualTo(Catalog.MaxNameLength));
                Assert.That(Profile.Sanitize(null), Is.Empty);
            });
        }

        [Test]
        public void DiffOnDevice_SameSettings_IsEmpty()
        {
            var profile = new Profile();

            Assert.That(profile.DiffOnDevice(profile.Clone()), Is.Empty);
        }

        [Test]
        public void DiffOnDevice_ReportsEveryDifferentSetting()
        {
            var profile = new Profile();
            var other = profile.Clone();
            other.Mapping[0].Target = "A";
            other.DeadzoneLeft = 20;
            other.RightTrigger.RapidTrigger = true;

            Assert.That(profile.DiffOnDevice(other), Has.Count.EqualTo(3));
        }

        [Test]
        public void DiffOnDevice_UnknownEffect_SkipsEffectAndColor()
        {
            var profile = new Profile();
            var other = profile.Clone();
            other.Lighting.Effect = Lighting.Unknown;
            other.Lighting.StaticIndex = 5;

            Assert.That(profile.DiffOnDevice(other), Is.Empty);
        }

        [Test]
        public void DiffOnDevice_ClutchOnlyComparedWhenMapped()
        {
            var profile = new Profile();
            var other = profile.Clone();
            other.ClutchLeft = 9;

            Assert.That(profile.DiffOnDevice(other), Is.Empty);

            profile.Mapping[0].Target = "SENSITIVITYCLUTCHLEFT";
            other.Mapping[0].Target = "SENSITIVITYCLUTCHLEFT";

            Assert.That(profile.DiffOnDevice(other), Has.Count.EqualTo(1));
        }

        [Test]
        public void ResetToDefaults_KeepsNameAndSetsRazerDefaults()
        {
            var profile = new Profile { Name = "Mine", VibrationLevel = 1, SleepMinutes = 60 };
            profile.Mapping[2].Target = "Y";
            profile.Lighting.Effect = "none";

            profile.ResetToDefaults();

            Assert.Multiple(() =>
            {
                Assert.That(profile.Name, Is.EqualTo("Mine"));
                Assert.That(profile.Mapping.All(m => m.Target == Catalog.NoMapping), Is.True);
                Assert.That(profile.VibrationLevel, Is.EqualTo(4));
                Assert.That(profile.SleepMinutes, Is.EqualTo(15));
                Assert.That(profile.Lighting.Effect, Is.EqualTo("spectrum"));
                Assert.That(profile.Lighting.Brightness, Is.EqualTo(100));
            });
        }

        [Test]
        public void Clone_IsIndependentAndKeepsId()
        {
            var profile = new Profile { Name = "A" };
            var copy = profile.Clone();
            copy.Name = "B";
            copy.Mapping[0].Target = "X";

            Assert.Multiple(() =>
            {
                Assert.That(copy.Id, Is.EqualTo(profile.Id));
                Assert.That(profile.Name, Is.EqualTo("A"));
                Assert.That(profile.GetMapping("M1"), Is.EqualTo(Catalog.NoMapping));
            });
        }

        [Test]
        public void Setters_ClampToFirmwareRanges()
        {
            var profile = new Profile { ClutchLeft = 50, DeadzoneLeft = -3, VibrationLevel = 9 };

            Assert.Multiple(() =>
            {
                Assert.That(profile.ClutchLeft, Is.EqualTo(10));
                Assert.That(profile.DeadzoneLeft, Is.Zero);
                Assert.That(profile.VibrationLevel, Is.EqualTo(6));
            });
        }
    }
}