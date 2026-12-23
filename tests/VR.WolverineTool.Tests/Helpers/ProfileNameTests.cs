using VR.WolverineTool.Helpers;
using VR.WolverineTool.Models;

namespace VR.WolverineTool.Tests.Helpers
{
    [TestFixture]
    public class ProfileNameTests
    {
        private const string Longest = "ABCDEFGHIJKLMNOPQRSTUVWX";

        [Test]
        public void MakeUnique_FreeName_StaysAsItIs()
        {
            Assert.That(ProfileName.MakeUnique("Sekiro", ["Bloodborne"]), Is.EqualTo("Sekiro"));
        }

        [Test]
        public void MakeUnique_TakenName_GetsTheFirstFreeNumber()
        {
            Assert.That(ProfileName.MakeUnique("Sekiro", ["sekiro", "Sekiro 2"]), Is.EqualTo("Sekiro 3"));
        }

        /// <summary>The number used to be cut off again, and the search for a free name never ended.</summary>
        [Test]
        public void MakeUnique_LongestName_IsShortenedToFitTheNumber()
        {
            var name = ProfileName.MakeUnique(Longest, [Longest]);

            Assert.That(name, Is.EqualTo("ABCDEFGHIJKLMNOPQRSTUV 2"));
            Assert.That(name, Has.Length.EqualTo(Catalog.MaxNameLength));
        }

        [Test]
        public void WithSuffix_KeepsTheSuffix()
        {
            Assert.That(ProfileName.WithSuffix(Longest, " copy"), Is.EqualTo("ABCDEFGHIJKLMNOPQRS copy"));
        }
    }
}
