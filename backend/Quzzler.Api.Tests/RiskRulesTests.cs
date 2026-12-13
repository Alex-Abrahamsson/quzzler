using Quzzler.Api.Rooms;

namespace Quzzler.Api.Tests;

public class RiskRulesTests
{
    [Fact]
    public void BonusOfferGoesToFirstCorrectPlayerAndRisksOnlyTheirQuestionGain()
    {
        var answers = new Dictionary<string, AnswerRecord>
        {
            ["wrong"] = new(1, 10, false, 0),
            ["fast"] = new(0, 50, true, 900),
            ["slow"] = new(0, 100, true, 800),
        };
        var gained = new Dictionary<string, int> { ["wrong"] = 0, ["fast"] = 900, ["slow"] = 800 };
        var bonus = RiskRules.Offer(gained.Keys, answers, gained, 1000);
        Assert.NotNull(bonus);
        Assert.Equal("fast", bonus.WinnerId);
        Assert.Equal(900, bonus.PointsAtRisk);
        Assert.Equal(16000, bonus.EndsAt);
    }

    [Fact]
    public void NoCorrectAnswerSkipsBonusOffer()
    {
        Assert.Null(RiskRules.Offer(["a"], new Dictionary<string, AnswerRecord>(),
            new Dictionary<string, int> { ["a"] = 0 }, 1000));
    }

    [Theory]
    [InlineData(true, 900)]
    [InlineData(false, -900)]
    [InlineData(null, -900)]
    public void BonusWinAddsOnlyRiskedGainAndLossRemovesOnlyIt(bool? correct, int delta)
    {
        var bonus = new BonusRecord("a", 900, 1000, 16000);
        var answer = correct is { } value ? new AnswerRecord(0, 100, value, 800) : null;
        Assert.Equal(delta, RiskRules.BonusDelta(bonus, answer));
        var earlierScore = 2500;
        Assert.Equal(correct == true ? earlierScore + 1800 : earlierScore,
            earlierScore + bonus.PointsAtRisk + RiskRules.BonusDelta(bonus, answer));
    }

    [Fact]
    public void WagersAddStakeForCorrectAndSubtractItForWrongOrMissingAnswers()
    {
        var answers = new Dictionary<string, AnswerRecord>
        {
            ["right"] = new(0, 100, true, 900),
            ["wrong"] = new(1, 100, false, 0),
            ["zero"] = new(0, 100, true, 900),
        };
        var bets = new Dictionary<string, int> { ["right"] = 400, ["wrong"] = 500, ["absent"] = 1000, ["zero"] = 0 };
        var gained = RiskRules.WagerScore(["right", "wrong", "absent", "zero", "unbet"], answers, bets);
        Assert.Equal(400, gained["right"]);
        Assert.Equal(-500, gained["wrong"]);
        Assert.Equal(-1000, gained["absent"]);
        Assert.Equal(0, gained["zero"]);
        Assert.Equal(0, gained["unbet"]);
    }
}
