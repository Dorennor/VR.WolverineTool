using VR.WolverineTool.Models;

namespace VR.WolverineTool.Tests.Models
{
    [TestFixture]
    public class CatalogTests
    {
        [TestCase("#FF0000", 0x0000FFu)]
        [TestCase("00FF00", 0x00FF00u)]
        [TestCase("#0000ff", 0xFF0000u)]
        public void HexToBgr_SwapsRedAndBlue(string hex, uint expected)
        {
            Assert.That(Catalog.HexToBgr(hex), Is.EqualTo(expected));
        }

        [TestCase("#00ff00", true)]
        [TestCase(" 00FF00 ", true)]
        [TestCase("#0f0", false)]
        [TestCase("#GG0000", false)]
        [TestCase(null, false)]
        public void IsHexColor(string? text, bool expected)
        {
            Assert.That(Catalog.IsHexColor(text), Is.EqualTo(expected));
        }

        [Test]
        public void NormalizeHexColor_AddsHashAndUpperCase()
        {
            Assert.That(Catalog.NormalizeHexColor(" 00ff0a "), Is.EqualTo("#00FF0A"));
        }

        [TestCase("staticex", "static")]
        [TestCase("spectrum", "spectrum")]
        [TestCase("none", "none")]
        [TestCase("wave", "static")]
        public void EffectFromRazer(string id, string expected)
        {
            Assert.That(Catalog.EffectFromRazer(id), Is.EqualTo(expected));
        }
    }
}