using System.Security.Cryptography;

namespace Quzzler.Api.Rooms;

public static class RiskRules
{
    public static BonusRecord? Offer(
        IEnumerable<string> playerIds,
        IReadOnlyDictionary<string, AnswerRecord> answers,
        IReadOnlyDictionary<string, int> gained,
        long now)
    {
        var correct = playerIds
            .Where(id => answers.TryGetValue(id, out var answer) && answer.IsCorrect)
            .ToArray();
        if (correct.Length == 0) return null;
        var earliest = correct.Min(id => answers[id].AnsweredAt);
        var tied = correct.Where(id => answers[id].AnsweredAt == earliest).ToArray();
        var winner = tied[RandomNumberGenerator.GetInt32(tied.Length)];
        return new(winner, gained[winner], now, now + 15000);
    }

    public static Dictionary<string, int> WagerScore(
        IEnumerable<string> players,
        IReadOnlyDictionary<string, AnswerRecord> answers,
        IReadOnlyDictionary<string, int> bets) =>
        players.ToDictionary(id => id, id =>
        {
            var bet = bets.GetValueOrDefault(id);
            return answers.TryGetValue(id, out var answer) && answer.IsCorrect ? bet : -bet;
        });

    public static int BonusDelta(BonusRecord bonus, AnswerRecord? answer) =>
        answer?.IsCorrect == true ? bonus.PointsAtRisk : -bonus.PointsAtRisk;
}
