namespace Quzzler.Api.Rooms;

public enum GameMode
{
    Standard,
    FastestFirst,
    PointThief,
    DoubleOrNothing,
    Final,
    Elimination,
    Sort,
    Number,
    Image,
    Audio,
    Mixed,
}

public static class RoundRules
{
    public static RoundRecord[] Build(GameMode mode, int questionCount)
    {
        if (questionCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(questionCount));
        }

        return mode switch
        {
            GameMode.Standard => [new(0, nameof(GameMode.Standard), 0, questionCount)],
            GameMode.FastestFirst => [new(0, nameof(GameMode.FastestFirst), 0, questionCount)],
            GameMode.PointThief => [new(0, nameof(GameMode.PointThief), 0, questionCount)],
            GameMode.DoubleOrNothing => [new(0, nameof(GameMode.DoubleOrNothing), 0, questionCount)],
            GameMode.Final => [new(0, nameof(GameMode.Final), 0, questionCount)],
            GameMode.Elimination or GameMode.Sort or GameMode.Number or GameMode.Image or GameMode.Audio =>
                [new(0, mode.ToString(), 0, questionCount)],
            GameMode.Mixed when questionCount == 1 => [new(0, nameof(GameMode.FastestFirst), 0, 1)],
            GameMode.Mixed => MixedRounds(questionCount),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
    }

    private static RoundRecord[] MixedRounds(int count)
    {
        string[] types = ["Standard", "FastestFirst", "PointThief", "DoubleOrNothing", "Final"];
        var rounds = new List<RoundRecord>();
        var roundCount = Math.Min(count, types.Length);
        var hasFinal = roundCount == types.Length;
        var ordinaryRounds = hasFinal ? roundCount - 1 : roundCount;
        var ordinaryQuestions = hasFinal ? count - 1 : count;
        var offset = 0;
        for (var i = 0; i < roundCount; i++)
        {
            var length = types[i] == "Final" ? 1
                : ordinaryQuestions / ordinaryRounds + (i < ordinaryQuestions % ordinaryRounds ? 1 : 0);
            rounds.Add(new(i, types[i], offset, length));
            offset += length;
        }
        return [.. rounds];
    }

    public static Dictionary<string, int> Score(
        string roundType,
        IEnumerable<string> playerIds,
        IReadOnlyDictionary<string, AnswerRecord> answers)
    {
        var players = playerIds.ToArray();
        var fastest = players
            .Where(id => answers.TryGetValue(id, out var answer) && answer.IsCorrect)
            .Select(id => (long?)answers[id].AnsweredAt)
            .Min();

        return players.ToDictionary(id => id, id =>
        {
            if (!answers.TryGetValue(id, out var answer) || !answer.IsCorrect)
            {
                return 0;
            }

            return roundType == nameof(GameMode.FastestFirst)
                ? answer.AnsweredAt == fastest ? 1000 : 500
                : answer.Points;
        });
    }
}
