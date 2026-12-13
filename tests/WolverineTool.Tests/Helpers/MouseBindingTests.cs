using System.Text.Json;

using WolverineTool.Helpers;
using WolverineTool.Models;

namespace WolverineTool.Tests.Helpers
{
    [TestFixture]
    public class MouseBindingTests
    {
        [Test]
        public void Encode_UsesSynapsesButtonCodeFunction()
        {
            var entry = new MappingEntry { Button = "M3" };
            entry.Choice = MappingEntry.MouseChoice(MouseButtons.Back);

            Assert.That(PcMapping.Encode(entry), Is.EqualTo((byte[])[0x01, 1, 4]));
        }

        [Test]
        public void Decode_ReadsAMouseButton()
        {
            var entry = new MappingEntry { Button = "M1", Target = "A" };

            var problem = PcMapping.Decode([2, 16, 0, 0x01, 1, 9], entry);

            Assert.Multiple(() =>
            {
                Assert.That(problem, Is.Null);
                Assert.That(entry.MouseButton, Is.EqualTo(MouseButtons.ScrollUp));
                Assert.That(entry.Target, Is.EqualTo(Catalog.NoMapping));
                Assert.That(entry.NeedsPcMode, Is.True, "Xbox mode can't store it");
            });
        }

        [Test]
        public void Choice_SwitchesBetweenMouseAndOtherKinds()
        {
            var entry = new MappingEntry { Button = "M1" };
            entry.Choice = MappingEntry.MediaChoice(0xCD);
            entry.Choice = MappingEntry.MouseChoice(MouseButtons.Left);
            var asMouse = (entry.MediaUsage, entry.MouseButton, entry.Choice);
            entry.Choice = "B";

            Assert.Multiple(() =>
            {
                Assert.That(asMouse, Is.EqualTo(((int?)null, (int?)1, "MOUSE:1")));
                Assert.That(entry.MouseButton, Is.Null);
                Assert.That(entry.Target, Is.EqualTo("B"));
            });
        }

        [Test]
        public void Json_KeepsTheMouseButton()
        {
            var entry = new MappingEntry { Button = "M2", MouseButton = MouseButtons.Right };

            var loaded = JsonSerializer.Deserialize<MappingEntry>(JsonSerializer.Serialize(entry, JsonDefaults.Options), JsonDefaults.Options)!;

            Assert.That(loaded.MouseButton, Is.EqualTo(MouseButtons.Right));
        }
    }
}
