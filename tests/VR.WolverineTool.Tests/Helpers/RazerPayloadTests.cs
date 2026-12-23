using System.Text.Json.Nodes;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models;

namespace VR.WolverineTool.Tests.Helpers
{
    [TestFixture]
    public class RazerPayloadTests
    {
        [Test]
        public void ToProfile_ReadsEverySection()
        {
            var payload = JsonNode.Parse("""
                {
                  "keymapping": { "M1": "A", "M2": "SENSITIVITYCLUTCHDUAL" },
                  "sensitivity": { "clutch": { "left": 3, "right": 8 } },
                  "triggerSettings": { "left": { "mode": "digital", "rangeFrom": 10, "rangeTo": 90, "actuationPoint": 25, "rapidTrigger": true } },
                  "deadzone": { "left": 4, "right": 12.4, "preventDoubleDeadzone": false },
                  "circularityMode": "circular",
                  "ignoreDiagonals": true,
                  "vibrationHaptics": 5,
                  "powersaving": { "enterSleepAfterMinutes": 30 },
                  "lighting": { "current": "staticex", "brightness": 60, "speed": 2, "static": { "mode": 1, "index": 3 } }
                }
                """);

            var profile = RazerPayload.ToProfile("Elden Ring", payload, "test");

            Assert.Multiple(() =>
            {
                Assert.That(profile.Name, Is.EqualTo("Elden Ring"));
                Assert.That(profile.GetMapping("M1"), Is.EqualTo("A"));
                Assert.That(profile.GetMapping("M2"), Is.EqualTo("SENSITIVITYCLUTCHDUAL"));
                Assert.That(profile.GetMapping("M3"), Is.EqualTo(Catalog.NoMapping));
                Assert.That(profile.ClutchLeft, Is.EqualTo(3));
                Assert.That(profile.ClutchRight, Is.EqualTo(8));
                Assert.That(profile.LeftTrigger.Mode, Is.EqualTo("digital"));
                Assert.That(profile.LeftTrigger.ActuationPoint, Is.EqualTo(25));
                Assert.That(profile.LeftTrigger.RapidTrigger, Is.True);
                Assert.That(profile.RightTrigger.Mode, Is.EqualTo("analog"));
                Assert.That(profile.DeadzoneRight, Is.EqualTo(12));
                Assert.That(profile.PreventDoubleDeadzone, Is.False);
                Assert.That(profile.Circularity, Is.EqualTo("circular"));
                Assert.That(profile.IgnoreDiagonals, Is.True);
                Assert.That(profile.VibrationLevel, Is.EqualTo(5));
                Assert.That(profile.SleepMinutes, Is.EqualTo(30));
                Assert.That(profile.Lighting.Effect, Is.EqualTo("static"));
                Assert.That(profile.Lighting.Brightness, Is.EqualTo(60));
                Assert.That(profile.Lighting.StaticMode, Is.EqualTo(1));
                Assert.That(profile.Lighting.StaticIndex, Is.EqualTo(3));
            });
        }

        [Test]
        public void ToProfile_NoPayload_GivesDefaultsWithSanitizedName()
        {
            var profile = RazerPayload.ToProfile("  Ünïcode name that is far too long for it  ", null, "test");

            Assert.Multiple(() =>
            {
                Assert.That(profile.Name, Is.EqualTo("ncode name that is far t"));
                Assert.That(profile.DeadzoneLeft, Is.EqualTo(7));
            });
        }

        [Test]
        public void ToProfile_ChangeInNestedSettings_RaisesProfileChanged()
        {
            var profile = RazerPayload.ToProfile("x", null, "test");
            var changed = 0;
            profile.Changed = () => changed++;

            profile.LeftTrigger.RangeTo = 50;
            profile.Mapping[0].Target = "B";

            Assert.That(changed, Is.EqualTo(2));
        }
    }
}