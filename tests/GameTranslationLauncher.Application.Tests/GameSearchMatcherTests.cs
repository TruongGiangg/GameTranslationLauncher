using GameTranslationLauncher.Application.Catalog;

namespace GameTranslationLauncher.Application.Tests;

[TestClass]
public sealed class GameSearchMatcherTests
{
    [TestMethod]
    [DataRow("", "Planet Zoo 2")]
    [DataRow("zoo", "Planet Zoo 2")]
    [DataRow("PLANETZOO", "Planet Zoo 2")]
    [DataRow("pz2", "Planet Zoo 2")]
    [DataRow("rdr2", "Red Dead Redemption 2")]
    [DataRow("witcher 3", "The Witcher 3: Wild Hunt")]
    [DataRow("dragon ball", "DRAGON BALL: Sparking! ZERO")]
    [DataRow("viet hoa", "Bản Việt hóa")]
    public void Matches_ReturnsTrue(string query, string name)
    {
        Assert.IsTrue(GameSearchMatcher.Matches(query, name));
    }

    [TestMethod]
    [DataRow("zoo3", "Planet Zoo 2")]
    [DataRow("elden", "Tiny Eden")]
    [DataRow("p2z", "Planet Zoo 2")]
    public void Matches_ReturnsFalse(string query, string name)
    {
        Assert.IsFalse(GameSearchMatcher.Matches(query, name));
    }

    [TestMethod]
    public void Matches_ChecksEveryCandidate()
    {
        Assert.IsTrue(GameSearchMatcher.Matches("planet-zoo-2", "Some Title", "planet-zoo-2"));
    }
}
