using System.Text.Json;

using WolverineTool.Helpers;
using WolverineTool.Models;

namespace WolverineTool.Tests.Models
{
    [TestFixture]
    public class MappingEntryTests
    {
        [Test]
        public void OldLibraryFiles_LoadWithoutKeyAndMedia()
        {
            var entry = JsonSerializer.Deserialize<MappingEntry>("""{ "button": "M1", "target": "A" }""", JsonDefaults.Options)!;

            Assert.Multiple(() =>
            {
                Assert.That(entry.Key, Is.Null);
                Assert.That(entry.MediaUsage, Is.Null);
                Assert.That(entry.DeviceValue, Is.EqualTo("A"));
            });
        }

        [Test]
        public void ControllerTargets_AreSavedLikeBefore()
        {
            var json = JsonSerializer.Serialize(new MappingEntry { Button = "M1", Target = "A" }, JsonDefaults.Options);

            Assert.Multiple(() =>
            {
                Assert.That(json, Does.Not.Contain("key").IgnoreCase);
                Assert.That(json, Does.Not.Contain("media").IgnoreCase);
                Assert.That(json, Does.Not.Contain("deviceValue").IgnoreCase);
            });
        }

        [Test]
        public void KeyStroke_RoundTrips()
        {
            var entry = new MappingEntry { Button = "M2", Key = new KeyStroke(0x06, 0x1E) };

            var json = JsonSerializer.Serialize(entry, JsonDefaults.Options);
            var loaded = JsonSerializer.Deserialize<MappingEntry>(json, JsonDefaults.Options)!;

            Assert.Multiple(() =>
            {
                Assert.That(loaded.Key, Is.EqualTo(entry.Key));
                Assert.That(loaded.DeviceValue, Is.EqualTo(entry.DeviceValue));
            });
        }

        [Test]
        public void DeviceValue_TellsBindingKindsApart()
        {
            var key = new MappingEntry { Button = "M1", Key = new KeyStroke(0, 0x09) };
            var media = new MappingEntry { Button = "M1", MediaUsage = 0xCD };

            Assert.That(key.DeviceValue, Is.Not.EqualTo(media.DeviceValue));
            Assert.That(media.DeviceValue, Is.Not.EqualTo(Catalog.NoMapping));
        }

        [Test]
        public void Choice_SwitchesTheKindOfBinding()
        {
            var entry = new MappingEntry { Button = "M1", Target = "A" };

            entry.Choice = MappingEntry.KeyChoice;

            Assert.Multiple(() =>
            {
                Assert.That(entry.Target, Is.EqualTo(Catalog.NoMapping));
                Assert.That(entry.Key, Is.EqualTo(KeyStroke.NotSet));
                Assert.That(entry.IsKey, Is.True);
            });

            entry.Choice = MappingEntry.MediaChoice(0xCD);

            Assert.Multiple(() =>
            {
                Assert.That(entry.Key, Is.Null);
                Assert.That(entry.MediaUsage, Is.EqualTo(0xCD));
                Assert.That(entry.Choice, Is.EqualTo("MEDIA:00CD"));
            });

            entry.Choice = "B";

            Assert.Multiple(() =>
            {
                Assert.That(entry.MediaUsage, Is.Null);
                Assert.That(entry.Target, Is.EqualTo("B"));
                Assert.That(entry.NeedsPcMode, Is.False);
            });
        }

        [Test]
        public void Choice_CountsAsOneEdit()
        {
            var entry = new MappingEntry { Button = "M1", Target = "A" };
            var edits = 0;
            entry.Changed = () => edits++;

            entry.Choice = MappingEntry.KeyChoice;
            entry.Capturing = true;

            Assert.That(edits, Is.EqualTo(1), "waiting for a key is not an edit");
        }

        [Test]
        public void UnsetKey_IsNotWritten()
        {
            var entry = new MappingEntry { Button = "M1", Key = KeyStroke.NotSet };

            Assert.That(PcMapping.Encode(entry), Is.Null);
        }
    }
}
