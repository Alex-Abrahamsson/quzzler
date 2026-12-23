using Quzzler.Api.Questions;
using Quzzler.Api.Rooms;

namespace Quzzler.Api.Tests;

public sealed class JeopardyRulesTests
{
    [Fact]
    public void BuildsSixCategoriesWithFiveDistinctQuestionsPerCategory()
    {
        var setup = JeopardyRules.Build(Questions(6, 6));

        Assert.NotNull(setup);
        Assert.Equal(JeopardyRules.CategoryCount, setup.Categories.Length);
        Assert.Equal(JeopardyRules.CellCount, setup.Questions.Length);
        for (var category = 0; category < setup.Categories.Length; category++)
        {
            var questions = Enumerable.Range(0, JeopardyRules.QuestionsPerCategory)
                .Select(row => setup.Questions[row * JeopardyRules.CategoryCount + category])
                .ToArray();
            Assert.All(questions, question => Assert.Equal(setup.Categories[category], question.Category));
            Assert.Equal(JeopardyRules.QuestionsPerCategory, questions.Select(question => question.Text).Distinct().Count());
        }
    }

    [Fact]
    public void RequiresSixCategoriesEachWithFiveValidTextQuestions()
    {
        Assert.Null(JeopardyRules.Build(Questions(5, 10)));
        Assert.Null(JeopardyRules.Build(Questions(6, 4)));
        Assert.Null(JeopardyRules.Build(Questions(6, 5)
            .Select(question => question with { Kind = "Choice" }).ToArray()));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(5, 100)]
    [InlineData(6, 200)]
    [InlineData(29, 500)]
    public void CellIndexDeterminesItsRowValue(int cell, int expected)
    {
        Assert.Equal(expected, JeopardyRules.CellValue(cell));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(30)]
    public void RejectsCellsOutsideBoard(int cell)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => JeopardyRules.CellValue(cell));
    }

    [Fact]
    public void WrongAnswersCanReduceScoresBelowZero()
    {
        Assert.Equal(-100, JeopardyRules.AddScore(100, -200));
    }

    [Fact]
    public void DetectsWhenEveryPlayerHasBuzzed()
    {
        Assert.False(JeopardyRules.AllPlayersBuzzed(["a", "b", "c"], ["a", "b"]));
        Assert.True(JeopardyRules.AllPlayersBuzzed(["a", "b", "c"], ["c", "a", "b"]));
    }

    [Theory]
    [InlineData("Cher")]
    [InlineData("CHEAR")]
    [InlineData("Ceh r")]
    public void TextAnswersIgnoreFormattingAndAllowOneTypo(string submitted)
    {
        Assert.True(JeopardyAnswerRules.IsCorrect(submitted, "Cher"));
    }

    [Theory]
    [InlineData("Astrid")]
    [InlineData("Lindgren")]
    [InlineData("Astrid Lindgren!")]
    public void TextAnswersAcceptConfiguredAliases(string submitted)
    {
        Assert.True(JeopardyAnswerRules.IsCorrect(
            submitted, "Astrid Lindgren", ["Astrid", "Lindgren"]));
    }

    [Fact]
    public void TextAnswersTolerateMissingSwedishDiacriticsAsOneTypo()
    {
        Assert.True(JeopardyAnswerRules.IsCorrect("pippi langstrump", "Pippi Långstrump"));
    }

    [Theory]
    [InlineData("Astra")]
    [InlineData("Che")]
    [InlineData("")]
    public void TextAnswersRejectIncorrectAndTooShortFuzzyMatches(string submitted)
    {
        Assert.False(JeopardyAnswerRules.IsCorrect(submitted, "Cher"));
    }

    private static Question[] Questions(int categoryCount, int questionsPerCategory) =>
        Enumerable.Range(0, categoryCount)
            .SelectMany(category => Enumerable.Range(0, questionsPerCategory)
                .Select(question => new Question(
                    $"Question {category}-{question}",
                    ["one", "two", "three", "four"],
                    question % 4,
                    $"Category {category}",
                    "Text",
                    CorrectAnswer: $"Answer {category}-{question}")))
            .ToArray();
}
