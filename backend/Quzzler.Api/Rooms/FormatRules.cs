namespace Quzzler.Api.Rooms;

public static class FormatRules
{
    public static bool ValidAnswer(QuestionRecord question, AnswerRequest answer) => question.Kind switch
    {
        "Number" => answer.OptionIndex == -1 && answer.Order is null &&
            answer.AnswerText is null && answer.Number is { } number && double.IsFinite(number) && Math.Abs(number) <= 1e12,
        "Sort" => answer.OptionIndex == -1 && answer.Number is null && answer.AnswerText is null &&
            answer.Order is { Length: 4 } &&
            answer.Order.Order().SequenceEqual(new[] { 0, 1, 2, 3 }),
        "Choice" or "Image" or "Audio" => answer.Order is null && answer.Number is null &&
            answer.AnswerText is null && answer.OptionIndex >= 0 && answer.OptionIndex < (question.Options?.Length ?? 0),
        "Text" => answer.OptionIndex == -1 && answer.Order is null && answer.Number is null &&
            answer.AnswerText is { Length: > 0 and <= 100 } answerText && !string.IsNullOrWhiteSpace(answerText),
        _ => false,
    };

    public static Dictionary<string, bool> Nearest(
        IEnumerable<string> playerIds, IReadOnlyDictionary<string, AnswerRecord> answers, double correctNumber)
    {
        var players = playerIds.ToArray();
        var distances = players.Where(id => answers.TryGetValue(id, out var answer) && answer.Number is not null)
            .ToDictionary(id => id, id => Math.Abs((decimal)answers[id].Number!.Value - (decimal)correctNumber));
        var nearest = distances.Count == 0 ? (decimal?)null : distances.Values.Min();
        return players.ToDictionary(id => id, id => distances.TryGetValue(id, out var distance) && distance == nearest);
    }
}
