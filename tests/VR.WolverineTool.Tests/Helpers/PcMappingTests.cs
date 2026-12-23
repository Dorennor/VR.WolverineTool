using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models;

namespace VR.WolverineTool.Tests.Helpers
{
    /// <summary>Replies are the bytes read from the controller on 2026-12-12 (after setting them in Synapse).</summary>
    [TestFixture]
    public class PcMappingTests
    {
        [TestCase(0x22, "X")]
        [TestCase(0x20, "A")]
        [TestCase(0x2D, "DOWN")]
        [TestCase(0x37, "SENSITIVITYCLUTCHLEFT")]
        public void Decode_ControllerButton(byte code, string target)
        {
            var entry = new MappingEntry { Button = "M1" };

            Assert.That(PcMapping.Decode([1, 16, 0, 0x10, 1, code], entry), Is.Null);
            Assert.That(entry.DeviceValue, Is.EqualTo(target));
        }

        [Test]
        public void Decode_KeyboardKeyWithModifiers()
        {
            var entry = new MappingEntry { Button = "M2" };

            Assert.That(PcMapping.Decode([1, 17, 0, 0x02, 2, 0x06, 0x1E], entry), Is.Null);
            Assert.Multiple(() =>
            {
                Assert.That(entry.Key, Is.EqualTo(new KeyStroke(0x06, 0x1E)), "Shift + Alt + 1");
                Assert.That(entry.Target, Is.EqualTo(Catalog.NoMapping));
            });
        }

        [Test]
        public void Decode_VolumeUpIsTheXboxModeTarget()
        {
            var entry = new MappingEntry { Button = "M3" };

            Assert.That(PcMapping.Decode([1, 18, 0, 0x0A, 2, 0xE9, 0x00], entry), Is.Null);
            Assert.That(entry.Target, Is.EqualTo("VOLUMEPLUS"));
        }

        [Test]
        public void Decode_OtherMediaKey()
        {
            var entry = new MappingEntry { Button = "M3" };

            Assert.That(PcMapping.Decode([1, 18, 0, 0x0A, 2, 0xCD, 0x00], entry), Is.Null);
            Assert.That(entry.MediaUsage, Is.EqualTo(0xCD), "play / pause");
        }

        [Test]
        public void Decode_ReplyShorterThanItsSize_IsAProblem()
        {
            Assert.That(PcMapping.Decode([1, 17, 0, 0x02, 2, 0x06], new MappingEntry { Button = "M2" }), Is.EqualTo("short reply"));
        }

        [Test]
        public void Decode_DisabledButton()
        {
            var entry = new MappingEntry { Button = "M6", Target = "A" };

            Assert.That(PcMapping.Decode([1, 21, 0, 0x00, 0], entry), Is.Null);
            Assert.That(entry.DeviceValue, Is.EqualTo(Catalog.NoMapping));
        }

        [Test]
        public void Decode_SynapseDefaultIsNoMapping()
        {
            var entry = new MappingEntry { Button = "M1", Target = "A" };

            Assert.That(PcMapping.Decode([2, 16, 0, 0x10, 1, 0x10], entry), Is.Null);
            Assert.That(entry.DeviceValue, Is.EqualTo(Catalog.NoMapping));
        }

        [Test]
        public void Decode_UnknownFunctionIsAProblem()
        {
            var entry = new MappingEntry { Button = "M1" };

            Assert.That(PcMapping.Decode([1, 16, 0, 0x03, 4, 1, 2, 3, 4], entry), Does.Contain("unknown function 03"));
            Assert.That(entry.DeviceValue, Is.EqualTo(Catalog.NoMapping));
        }

        [TestCase("A", new byte[] { 0x10, 1, 0x20 })]
        [TestCase("NONE", new byte[] { 0x10, 1, 0x10 })]
        [TestCase("VOLUMEMINUS", new byte[] { 0x0A, 2, 0xEA, 0x00 })]
        public void Encode_Targets(string target, byte[] expected)
        {
            Assert.That(PcMapping.Encode(new MappingEntry { Button = "M1", Target = target }), Is.EqualTo(expected));
        }

        [Test]
        public void Encode_KeyAndMedia()
        {
            Assert.Multiple(() =>
            {
                Assert.That(PcMapping.Encode(new MappingEntry { Button = "M1", Key = new KeyStroke(0x06, 0x1E) }), Is.EqualTo(new byte[] { 0x02, 2, 0x06, 0x1E }));
                Assert.That(PcMapping.Encode(new MappingEntry { Button = "M1", MediaUsage = 0x0183 }), Is.EqualTo(new byte[] { 0x0A, 2, 0x83, 0x01 }));
                Assert.That(PcMapping.Encode(new MappingEntry { Button = "M1", Target = "SOMETHINGNEW" }), Is.Null);
            });
        }

        [Test]
        public void EncodeThenDecode_RoundTripsEveryTarget()
        {
            foreach (var target in new[] { "A", "B", "LB", "RT", "R3", "UP", "MENU", "SENSITIVITYCLUTCHDUAL", "VOLUMEPLUS", "NONE" })
            {
                var entry = new MappingEntry { Button = "M4", Target = target };
                var back = new MappingEntry { Button = "M4" };

                Assert.That(PcMapping.Decode([1, 19, 0, .. PcMapping.Encode(entry)!], back), Is.Null, target);
                Assert.That(back.DeviceValue, Is.EqualTo(target));
            }
        }

        [Test]
        public void ButtonIdAndControllerCode()
        {
            Assert.Multiple(() =>
            {
                Assert.That(PcMapping.ButtonId("M1"), Is.EqualTo(16));
                Assert.That(PcMapping.ButtonId("M6"), Is.EqualTo(21));
                Assert.That(PcMapping.ControllerCode("RB"), Is.EqualTo(37));
                Assert.That(PcMapping.ControllerCode("VOLUMEPLUS"), Is.Null);
                Assert.Throws<ArgumentException>(() => PcMapping.ButtonId("A"));
            });
        }
    }
}