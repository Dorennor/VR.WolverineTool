using VR.WolverineTool.Helpers;

namespace VR.WolverineTool.Tests.Helpers
{
    [TestFixture]
    public class PathHelperTests
    {
        [TestCase(@"C:\Data\Sub", @"C:\Data", true)]
        [TestCase(@"C:\Data", @"C:\Data\", true)]
        [TestCase(@"C:\Database", @"C:\Data", false)]
        [TestCase(@"D:\Data", @"C:\Data", false)]
        public void IsInside(string candidate, string folder, bool expected)
        {
            Assert.That(PathHelper.IsInside(candidate, folder), Is.EqualTo(expected));
        }

        [Test]
        public void SamePath_IgnoresQuotesCaseAndTrailingSlash()
        {
            Assert.That(PathHelper.SamePath("\"C:\\Data\\\" ", @"c:\data"), Is.True);
        }

        [Test]
        public void NormalizeTyped_TrimsQuotesAndTrailingSlash()
        {
            Assert.That(PathHelper.NormalizeTyped(" \"C:\\Data\\\" "), Is.EqualTo(@"C:\Data"));
        }
    }
}