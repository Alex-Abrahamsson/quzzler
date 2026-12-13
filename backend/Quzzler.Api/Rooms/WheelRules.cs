using System.Security.Cryptography;

namespace Quzzler.Api.Rooms;

public static class WheelRules
{
    public const int MaxSteal = 500;
    private const double DegreesPerSecond = 360;

    public static WheelRecord? Create(
        IReadOnlyDictionary<string, PlayerRecord> players,
        IReadOnlyDictionary<string, AnswerRecord> answers,
        long now)
    {
        if (players.Count < 2) return null;

        var correct = players.Keys
            .Where(id => answers.TryGetValue(id, out var answer) && answer.IsCorrect)
            .ToArray();
        if (correct.Length == 0) return null;

        var earliest = correct.Min(id => answers[id].AnsweredAt);
        var tied = correct.Where(id => answers[id].AnsweredAt == earliest).ToArray();
        var winner = tied[RandomNumberGenerator.GetInt32(tied.Length)];
        var candidates = players.Values
            .Where(player => player.Id != winner)
            .OrderBy(player => player.JoinedAt)
            .ThenBy(player => player.Id, StringComparer.Ordinal)
            .Select(player => player.Id)
            .ToArray();
        return new(winner, candidates, now, now + 15000);
    }

    public static WheelRecord Stop(WheelRecord wheel, long now, int targetIndex)
    {
        if (wheel.StoppedAt is not null) throw new InvalidOperationException("Wheel already stopped.");
        if (now < wheel.StartedAt) throw new ArgumentOutOfRangeException(nameof(now));
        if (targetIndex < 0 || targetIndex >= wheel.CandidateIds.Length)
            throw new ArgumentOutOfRangeException(nameof(targetIndex));

        var stopAngle = (now - wheel.StartedAt) * DegreesPerSecond / 1000;
        var targetAngle = (360 - (targetIndex + 0.5) * 360 / wheel.CandidateIds.Length) % 360;
        var distance = 720 + (targetAngle - stopAngle % 360 + 360) % 360;
        // Constant deceleration: starts at the spinning speed and ends at rest.
        var duration = (long)Math.Round(2 * distance / DegreesPerSecond * 1000);
        return wheel with
        {
            StoppedAt = now,
            EndsAt = now + duration,
            StopAngle = stopAngle,
            EndAngle = stopAngle + distance,
            TargetIndex = targetIndex,
        };
    }

    public static int Transfer(WheelRecord wheel, IDictionary<string, int> scores)
    {
        if (wheel.Amount is not null) throw new InvalidOperationException("Points already transferred.");
        if (wheel.TargetIndex is not { } targetIndex)
            throw new InvalidOperationException("Wheel has no target.");
        var targetId = wheel.CandidateIds[targetIndex];
        if (targetId == wheel.WinnerId) throw new InvalidOperationException("Cannot steal from yourself.");
        var amount = Math.Min(MaxSteal, Math.Max(0, scores.TryGetValue(targetId, out var score) ? score : 0));
        scores[targetId] = Math.Max(0, score) - amount;
        scores[wheel.WinnerId] = (scores.TryGetValue(wheel.WinnerId, out var winnerScore) ? winnerScore : 0) + amount;
        return amount;
    }
}
