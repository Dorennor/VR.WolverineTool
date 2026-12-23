using System.Windows.Input;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models;

namespace VR.WolverineTool.Tests.Helpers
{
    [TestFixture]
    public class HidKeysTests
    {
        [TestCase(Key.A, 0x04)]
        [TestCase(Key.F, 0x09)]
        [TestCase(Key.Z, 0x1D)]
        [TestCase(Key.D1, 0x1E)]
        [TestCase(Key.D0, 0x27)]
        [TestCase(Key.F1, 0x3A)]
        [TestCase(Key.F12, 0x45)]
        [TestCase(Key.Space, 0x2C)]
        [TestCase(Key.NumPad1, 0x59)]
        [TestCase(Key.Up, 0x52)]
        public void FromKey_UsesHidUsages(Key key, int usage)
        {
            Assert.That(HidKeys.FromKey(key), Is.EqualTo((byte)usage));
        }

        [TestCase(Key.LeftShift)]
        [TestCase(Key.LeftCtrl)]
        [TestCase(Key.VolumeUp)]
        public void FromKey_ModifiersAndUnsupportedKeysAreNull(Key key)
        {
            Assert.That(HidKeys.FromKey(key), Is.Null);
        }

        [Test]
        public void FromModifiers_MatchesTheCapturedSynapseBits()
        {
            // Shift+Alt+1 read back from the controller as 06 1E.
            Assert.That(HidKeys.FromModifiers(ModifierKeys.Shift | ModifierKeys.Alt), Is.EqualTo(0x06));
        }

        [TestCase(0x06, 0x1E, "Shift+Alt+1")]
        [TestCase(0x00, 0x09, "F")]
        [TestCase(0x01, 0x2C, "Ctrl+Space")]
        [TestCase(0x10, 0x04, "Ctrl+A")]
        public void Describe(int modifiers, int usage, string expected)
        {
            Assert.That(HidKeys.Describe(new KeyStroke((byte)modifiers, (byte)usage)), Is.EqualTo(expected));
        }

        [Test]
        public void EveryKeyHasAName()
        {
            foreach (var key in Enum.GetValues<Key>())
            {
                if (HidKeys.FromKey(key) is { } usage)
                    Assert.That(HidKeys.UsageName(usage), Does.Not.StartWith("0x"), key.ToString());
            }
        }
    }
}