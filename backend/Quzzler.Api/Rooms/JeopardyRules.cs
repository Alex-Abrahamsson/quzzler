using Quzzler.Api.Questions;

namespace Quzzler.Api.Rooms;

public sealed record JeopardySetup(string[] Categories, Question[] Questions);

public static class JeopardyRules
{
    public const int CategoryCount = 6;
    public const int QuestionsPerCategory = 5;
    public const int ReadingSeconds = 5;
    public const int BuzzSeconds = 15;
    public const int AnswerSeconds = 20;
    public const int RevealSeconds = 6;
    public const int CellCount = CategoryCount * QuestionsPerCategory;

    public static JeopardySetup? Build(IReadOnlyList<Question> questions)
    {
        var categories = questions
            .Where(question => question.Kind == "Text" &&
                !string.IsNullOrWhiteSpace(question.Category) &&
                !string.IsNullOrWhiteSpace(question.CorrectAnswer))
            .GroupBy(question => question.Category, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Select(question => question.Text).Distinct(StringComparer.Ordinal).Count() >= QuestionsPerCategory)
            .OrderBy(_ => Random.Shared.Next())
            .Take(CategoryCount)
            .ToArray();

        if (categories.Length < CategoryCount) return null;

        var selectedCategories = categories.Select(group => group.First().Category).ToArray();
        var boardQuestions = new Question[CellCount];
        for (var categoryIndex = 0; categoryIndex < categories.Length; categoryIndex++)
        {
            var categoryQuestions = categories[categoryIndex]
                .GroupBy(question => question.Text, StringComparer.Ordinal)
                .Select(group => group.First())
                .OrderBy(_ => Random.Shared.Next())
                .Take(QuestionsPerCategory)
                .ToArray();

            for (var row = 0; row < QuestionsPerCategory; row++)
                boardQuestions[row * CategoryCount + categoryIndex] = categoryQuestions[row];
        }

        return new(selectedCategories, boardQuestions);
    }

    public static int CellValue(int cellIndex) =>
        cellIndex is >= 0 and < CellCount
            ? (cellIndex / CategoryCount + 1) * 100
            : throw new ArgumentOutOfRangeException(nameof(cellIndex));

    public static bool AllPlayersBuzzed(IEnumerable<string> playerIds, IEnumerable<string> buzzedIds)
    {
        var buzzed = buzzedIds.ToHashSet(StringComparer.Ordinal);
        return playerIds.All(buzzed.Contains);
    }

    public static int AddScore(int score, int delta) => score + delta;
}
