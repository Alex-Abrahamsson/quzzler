using Quzzler.Api.Rooms;

namespace Quzzler.Api.Tests;

public class LifeRulesTests
{
    [Fact]
    public void WrongOrMissingAnswerCostsOneLifeButEliminatedPlayersStayOut()
    {
        var result = LifeRules.Reveal(new Dictionary<string, int> { ["right"] = 2, ["wrong"] = 2, ["missing"] = 2, ["out"] = 0 },
            new Dictionary<string, bool> { ["right"] = true, ["wrong"] = false, ["out"] = true }, false);
        Assert.Equal(2, result.Lives["right"]);
        Assert.Equal(1, result.Lives["wrong"]);
        Assert.Equal(1, result.Lives["missing"]);
        Assert.Equal(0, result.Lives["out"]);
        Assert.Null(result.Winners);
    }

    [Fact]
    public void LastSurvivorWins()
    {
        var result = LifeRules.Reveal(new Dictionary<string, int> { ["a"] = 1, ["b"] = 1 },
            new Dictionary<string, bool> { ["a"] = true, ["b"] = false }, false);
        Assert.NotNull(result.Winners);
        Assert.Equal(["a"], result.Winners);
        Assert.Equal(0, result.Lives["b"]);
    }

    [Fact]
    public void SimultaneousLastLifeLossRestoresOnlyTiedPlayersForSuddenDeath()
    {
        var result = LifeRules.Reveal(new Dictionary<string, int> { ["a"] = 1, ["b"] = 1, ["out"] = 0 },
            new Dictionary<string, bool>(), true);
        Assert.True(result.SuddenDeath);
        Assert.Null(result.Winners);
        Assert.Equal(1, result.Lives["a"]);
        Assert.Equal(1, result.Lives["b"]);
        Assert.Equal(0, result.Lives["out"]);
    }

    [Fact]
    public void SurvivorsShareRoundWinAtQuestionLimit()
    {
        var result = LifeRules.Reveal(new Dictionary<string, int> { ["a"] = 2, ["b"] = 2 },
            new Dictionary<string, bool> { ["a"] = true, ["b"] = true }, true);
        Assert.NotNull(result.Winners);
        Assert.Equal(["a", "b"], result.Winners);
    }

    [Fact]
    public void SuddenDeathContinuesWhenEveryoneAnswersCorrectly()
    {
        var result = LifeRules.Reveal(new Dictionary<string, int> { ["a"] = 1, ["b"] = 1 },
            new Dictionary<string, bool> { ["a"] = true, ["b"] = true }, true, true);
        Assert.True(result.SuddenDeath);
        Assert.Null(result.Winners);
        Assert.All(result.Lives.Values, life => Assert.Equal(1, life));
    }
}
