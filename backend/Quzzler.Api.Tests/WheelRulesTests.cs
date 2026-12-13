using Quzzler.Api.Rooms;

namespace Quzzler.Api.Tests;

public class WheelRulesTests
{
    private static readonly Dictionary<string, PlayerRecord> Players = new()
    {
        ["a"] = new("a", "A", 0),
        ["b"] = new("b", "B", 1),
        ["c"] = new("c", "C", 2),
    };

    [Fact]
    public void EarliestCorrectPlayerWinsAndNeverAppearsOnWheel()
    {
        var wheel = WheelRules.Create(Players, new Dictionary<string, AnswerRecord>
        {
            ["c"] = new(0, 200, true, 900),
            ["a"] = new(1, 10, false, 0),
            ["b"] = new(0, 100, true, 500),
            ["outsider"] = new(0, 0, true, 1000),
        }, 1000);

        Assert.NotNull(wheel);
        Assert.Equal("b", wheel.WinnerId);
        Assert.Equal(["a", "c"], wheel.CandidateIds);
        Assert.Equal(16000, wheel.StopDeadlineAt);
    }

    [Fact]
    public void TiedCorrectPlayersProduceOneEligibleWinner()
    {
        var wheel = WheelRules.Create(Players, new Dictionary<string, AnswerRecord>
        {
            ["a"] = new(0, 100, true, 500),
            ["b"] = new(0, 100, true, 500),
        }, 1000);

        Assert.NotNull(wheel);
        Assert.Contains(wheel.WinnerId, new[] { "a", "b" });
        Assert.DoesNotContain(wheel.WinnerId, wheel.CandidateIds);
        Assert.Equal(2, wheel.CandidateIds.Length);
    }

    [Fact]
    public void NoCorrectAnswerOrNoOpponentSkipsWheel()
    {
        Assert.Null(WheelRules.Create(Players, new Dictionary<string, AnswerRecord>(), 0));
        Assert.Null(WheelRules.Create(Players,
            new Dictionary<string, AnswerRecord> { ["a"] = new(1, 1, false, 0) }, 0));
        Assert.Null(WheelRules.Create(new Dictionary<string, PlayerRecord> { ["a"] = Players["a"] },
            new Dictionary<string, AnswerRecord> { ["a"] = new(0, 1, true, 900) }, 0));
    }

    [Theory]
    [InlineData(1, 0, 1000)]
    [InlineData(2, 0, 1327)]
    [InlineData(2, 1, 1400)]
    [InlineData(7, 0, 15100)]
    [InlineData(7, 6, 15999)]
    public void BrakingLandsAtTargetCenterAndStartsAtSpinningSpeed(int count, int target, long stoppedAt)
    {
        var wheel = new WheelRecord("winner", Enumerable.Range(0, count).Select(i => $"p{i}").ToArray(), 100, 15100);
        var stopped = WheelRules.Stop(wheel, stoppedAt, target);

        Assert.Equal((stoppedAt - 100) * 360 / 1000.0, stopped.StopAngle);
        Assert.InRange(stopped.EndsAt!.Value - stoppedAt, 4000, 6000);
        Assert.InRange(stopped.EndAngle!.Value - stopped.StopAngle!.Value, 720, 1080);
        var center = (target + 0.5) * 360 / count;
        var alignment = (stopped.EndAngle.Value + center) % 360;
        Assert.True(alignment < 0.000001 || 360 - alignment < 0.000001);
        var initialSpeed = 2 * (stopped.EndAngle.Value - stopped.StopAngle.Value) / (stopped.EndsAt.Value - stoppedAt) * 1000;
        Assert.InRange(initialSpeed, 359.9, 360.1);
        Assert.Equal(target, stopped.TargetIndex);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    [InlineData(1000, 500)]
    public void TransferIsCappedConservesPointsAndCannotMakeVictimNegative(int victimScore, int expectedAmount)
    {
        var stopped = WheelRules.Stop(new("winner", ["victim"], 0, 15000), 1000, 0);
        var scores = new Dictionary<string, int> { ["winner"] = 700, ["victim"] = victimScore, ["other"] = 300 };

        var amount = WheelRules.Transfer(stopped, scores);

        Assert.Equal(expectedAmount, amount);
        Assert.Equal(700 + expectedAmount, scores["winner"]);
        Assert.Equal(victimScore - expectedAmount, scores["victim"]);
        Assert.Equal(300, scores["other"]);
        Assert.Equal(1000 + victimScore, scores.Values.Sum());
        Assert.Throws<InvalidOperationException>(() => WheelRules.Transfer(stopped with { Amount = amount }, scores));
    }

    [Fact]
    public void AlreadyStoppedWheelCannotBeRerolled()
    {
        var stopped = WheelRules.Stop(new("winner", ["a", "b"], 0, 15000), 1000, 0);
        Assert.Throws<InvalidOperationException>(() => WheelRules.Stop(stopped, 1100, 1));
    }
}
