using VR.WolverineTool.Helpers;

namespace VR.WolverineTool.Tests.Helpers
{
    [TestFixture]
    public class ProfileSearchTests
    {
        [TestCase("Assassin's Creed", "assassins")]
        [TestCase("Assassin's Creed", "creed assassin")]
        [TestCase("Assassin's Creed", "ac")]
        [TestCase("God of War", "gow")]
        [TestCase("Red Dead Redemption", "rdr")]
        [TestCase("Dark Souls", "darksouls")]
        [TestCase("Bloodborne", "blodborne")]
        [TestCase("Elden Ring", "")]
        [TestCase("Pokémon", "pokemon")]
        public void Matches_FindsForgivingQueries(string name, string query)
        {
            Assert.That(ProfileSearch.Matches(name, query), Is.True);
        }

        [TestCase("Hogwarts Legacy", "ac")]
        [TestCase("Elden Ring", "souls")]
        [TestCase("Bloodborne", "xyzzy")]
        public void Matches_RejectsUnrelatedQueries(string name, string query)
        {
            Assert.That(ProfileSearch.Matches(name, query), Is.False);
        }

        [Test]
        public void Matches_QueryTypedInUkrainianLayout_IsTriedAsLatin()
        {
            // "пщц" is "gow" typed on the Ukrainian layout.
            Assert.That(ProfileSearch.Matches("God of War", "пщц"), Is.True);
        }

        [Test]
        public void Normalize_DropsCaseAccentsAndApostrophes()
        {
            Assert.That(ProfileSearch.Normalize("Assassin's Créed: II"), Is.EqualTo("assassins creed  ii"));
        }

        [Test]
        public void StartsWith_ComparesNormalizedNames()
        {
            Assert.Multiple(() =>
            {
                Assert.That(ProfileSearch.StartsWith("Élden Ring", "eld"), Is.True);
                Assert.That(ProfileSearch.StartsWith("Elden Ring", "ring"), Is.False);
            });
        }
    }
}