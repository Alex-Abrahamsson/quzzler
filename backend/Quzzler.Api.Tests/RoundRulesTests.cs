using Quzzler.Api.Rooms;

namespace Quzzler.Api.Tests;

public class RoundRulesTests
{
    [Theory]
    [InlineData(10, 3, 2, 2, 2, 1)]
    [InlineData(9, 2, 2, 2, 2, 1)]
    [InlineData(5, 1, 1, 1, 1, 1)]
    [InlineData(4, 1, 1, 1, 1, 0)]
    [InlineData(3, 1, 1, 1, 0, 0)]
    public void MixedMatchCoversEveryQuestionOnce(
        int count, int standardCount, int fastestCount, int thiefCount, int doubleCount, int finalCount)
    {
        var rounds = RoundRules.Build(GameMode.Mixed, count);

        Assert.Equal(new RoundRecord(0, "Standard", 0, standardCount), rounds[0]);
        Assert.Equal(new RoundRecord(1, "FastestFirst", standardCount, fastestCount), rounds[1]);
        Assert.Equal(new RoundRecord(2, "PointThief", standardCount + fastestCount, thiefCount), rounds[2]);
        if (doubleCount > 0)
            Assert.Equal(new RoundRecord(3, "DoubleOrNothing", standardCount + fastestCount + thiefCount, doubleCount), rounds[3]);
        if (finalCount > 0)
            Assert.Equal(new RoundRecord(4, "Final", count - 1, 1), rounds[4]);
        Assert.Equal(count, rounds.Sum(round => round.QuestionCount));
        Assert.Equal(Enumerable.Range(0, count),
            rounds.SelectMany(round => Enumerable.Range(round.FirstQuestionIndex, round.QuestionCount)));
        Assert.All(rounds, round => Assert.True(round.QuestionCount > 0));
    }

    [Fact]
    public void TwoQuestionMixedMatchHasNoEmptyThiefRound()
    {
        Assert.Equal(
            [new RoundRecord(0, "Standard", 0, 1), new RoundRecord(1, "FastestFirst", 1, 1)],
            RoundRules.Build(GameMode.Mixed, 2));
    }

    [Fact]
    public void OneQuestionMixedMatchHasNoEmptyRound()
    {
        Assert.Equal(
            new RoundRecord(0, "FastestFirst", 0, 1),
            Assert.Single(RoundRules.Build(GameMode.Mixed, 1)));
    }

    [Theory]
    [InlineData(GameMode.Standard, "Standard")]
    [InlineData(GameMode.FastestFirst, "FastestFirst")]
    [InlineData(GameMode.PointThief, "PointThief")]
    [InlineData(GameMode.DoubleOrNothing, "DoubleOrNothing")]
    [InlineData(GameMode.Final, "Final")]
    public void SingleModeUsesAllQuestions(GameMode mode, string type)
    {
        Assert.Equal(new RoundRecord(0, type, 0, 10), Assert.Single(RoundRules.Build(mode, 10)));
    }

    [Fact]
    public void FastestCorrectAnswerWinsRegardlessOfInsertionOrderOrStoredPoints()
    {
        var answers = new Dictionary<string, AnswerRecord>
        {
            ["slow"] = new(0, 200, true, 900),
            ["wrong"] = new(1, 50, false, 0),
            ["fast"] = new(0, 100, true, 700),
        };

        var gained = RoundRules.Score("FastestFirst", ["slow", "wrong", "fast", "absent"], answers);

        Assert.Equal(1000, gained["fast"]);
        Assert.Equal(500, gained["slow"]);
        Assert.Equal(0, gained["wrong"]);
        Assert.Equal(0, gained["absent"]);
    }

    [Fact]
    public void CorrectAnswersInSameMillisecondShareFirstPlace()
    {
        var answers = new Dictionary<string, AnswerRecord>
        {
            ["a"] = new(0, 100, true, 0),
            ["b"] = new(0, 100, true, 0),
        };

        Assert.All(RoundRules.Score("FastestFirst", answers.Keys, answers).Values, points => Assert.Equal(1000, points));
    }

    [Fact]
    public void NobodyCorrectOrNobodyAnsweringAwardsNoPoints()
    {
        Assert.Equal(0, RoundRules.Score("FastestFirst", ["a"], new Dictionary<string, AnswerRecord>())["a"]);
        Assert.Equal(0, RoundRules.Score("FastestFirst", ["a"],
            new Dictionary<string, AnswerRecord> { ["a"] = new(0, 100, false, 0) })["a"]);
    }

    [Fact]
    public void AnswersFromNonPlayersCannotTakeFirstPlace()
    {
        var answers = new Dictionary<string, AnswerRecord>
        {
            ["outsider"] = new(0, 10, true, 0),
            ["player"] = new(0, 100, true, 0),
        };

        Assert.Equal(1000, RoundRules.Score("FastestFirst", ["player"], answers)["player"]);
    }

    [Theory]
    [InlineData("Standard")]
    [InlineData("PointThief")]
    [InlineData("DoubleOrNothing")]
    public void TimeBasedScoringAndMissingAnswersEarnZero(string roundType)
    {
        var answers = new Dictionary<string, AnswerRecord>
        {
            ["a"] = new(0, 100, true, 850),
            ["b"] = new(0, 200, true, 650),
            ["wrong"] = new(1, 150, false, 0),
        };
        var gained = RoundRules.Score(roundType, ["a", "b", "wrong", "absent"], answers);

        Assert.Equal(850, gained["a"]);
        Assert.Equal(650, gained["b"]);
        Assert.Equal(0, gained["wrong"]);
        Assert.Equal(0, gained["absent"]);
    }
}
