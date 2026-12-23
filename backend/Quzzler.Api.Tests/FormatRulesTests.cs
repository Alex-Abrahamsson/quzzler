using Quzzler.Api.Questions;
using Quzzler.Api.Rooms;

namespace Quzzler.Api.Tests;

public class FormatRulesTests
{
    private static QuestionRecord Question(string kind) => new(0, "Test", ["A", "B", "C", "D"], 0, 20000, kind);

    [Fact]
    public void SortingRequiresExactlyOneOfEveryIndexAndNoOtherAnswerShape()
    {
        Assert.True(FormatRules.ValidAnswer(Question("Sort"), new("a", Order: [2, 0, 3, 1])));
        Assert.False(FormatRules.ValidAnswer(Question("Sort"), new("a", Order: [0, 0, 2, 3])));
        Assert.False(FormatRules.ValidAnswer(Question("Sort"), new("a", Order: [0, 1, 2])));
        Assert.False(FormatRules.ValidAnswer(Question("Sort"), new("a", Order: [0, 1, 2, 4])));
        Assert.False(FormatRules.ValidAnswer(Question("Sort"), new("a", 0, Order: [0, 1, 2, 3])));
        Assert.False(FormatRules.ValidAnswer(Question("Sort"), new("a", Number: 10)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10.5)]
    [InlineData(1000000000000)]
    public void NumericAnswersAllowFiniteBoundedDecimals(double value)
    {
        Assert.True(FormatRules.ValidAnswer(Question("Number"), new("a", Number: value)));
    }

    [Fact]
    public void NumericAnswersRejectMissingNonfiniteAndOversizedValues()
    {
        Assert.False(FormatRules.ValidAnswer(Question("Number"), new("a")));
        Assert.False(FormatRules.ValidAnswer(Question("Number"), new("a", Number: double.NaN)));
        Assert.False(FormatRules.ValidAnswer(Question("Number"), new("a", Number: double.PositiveInfinity)));
        Assert.False(FormatRules.ValidAnswer(Question("Number"), new("a", Number: 1e13)));
        Assert.False(FormatRules.ValidAnswer(Question("Number"), new("a", 0, Number: 10)));
    }

    [Fact]
    public void EqualDistancesShareNearestAndMissingOrOutsiderAnswersCannotWin()
    {
        var answers = new Dictionary<string, AnswerRecord>
        {
            ["a"] = new(-1, 1, false, 0, Number: 8),
            ["b"] = new(-1, 2, false, 0, Number: 12),
            ["far"] = new(-1, 0, false, 0, Number: 100),
            ["outsider"] = new(-1, 0, false, 0, Number: 10),
        };
        var nearest = FormatRules.Nearest(["a", "b", "far", "absent"], answers, 10);
        Assert.True(nearest["a"]);
        Assert.True(nearest["b"]);
        Assert.False(nearest["far"]);
        Assert.False(nearest["absent"]);
        Assert.All(FormatRules.Nearest(["a"], new Dictionary<string, AnswerRecord>(), 10).Values, Assert.False);
    }

    [Fact]
    public void DecimalGuessesDoNotBreakMathematicallyEqualDistances()
    {
        var answers = new Dictionary<string, AnswerRecord>
        {
            ["a"] = new(-1, 1, false, 0, Number: 0.2),
            ["b"] = new(-1, 2, false, 0, Number: 0.4),
        };
        Assert.All(FormatRules.Nearest(answers.Keys, answers, 0.3).Values, Assert.True);
    }

    [Theory]
    [InlineData("Choice")]
    [InlineData("Image")]
    [InlineData("Audio")]
    public void ChoiceMediaAnswersStillRequireAValidOption(string kind)
    {
        Assert.True(FormatRules.ValidAnswer(Question(kind), new("a", 2)));
        Assert.False(FormatRules.ValidAnswer(Question(kind), new("a", 4)));
        Assert.False(FormatRules.ValidAnswer(Question(kind), new("a", 2, Number: 20)));
    }

    [Fact]
    public void TextAnswersRequireOneNonblankBoundedTextValue()
    {
        Assert.True(FormatRules.ValidAnswer(Question("Text"), new("a", AnswerText: "Cher")));
        Assert.False(FormatRules.ValidAnswer(Question("Text"), new("a")));
        Assert.False(FormatRules.ValidAnswer(Question("Text"), new("a", AnswerText: " ")));
        Assert.False(FormatRules.ValidAnswer(Question("Text"), new("a", 0, AnswerText: "Cher")));
        Assert.False(FormatRules.ValidAnswer(Question("Text"), new("a", AnswerText: new string('x', 101))));
    }

    [Fact]
    public void FirestoreFormatsRequireTheirCorrectAnswerAndSafeLocalMedia()
    {
        Assert.True(new QuestionDocument { Kind = "Number", Text = "T", CorrectNumber = 10 }.IsValid);
        Assert.False(new QuestionDocument { Kind = "Number", Text = "T" }.IsValid);
        Assert.True(new QuestionDocument { Kind = "Sort", Text = "T", Options = ["A", "B", "C", "D"], CorrectOrder = [3, 1, 2, 0] }.IsValid);
        Assert.False(new QuestionDocument { Kind = "Sort", Text = "T", Options = ["A", "B", "C", "D"], CorrectOrder = [0, 0, 2, 3] }.IsValid);
        Assert.True(new QuestionDocument { Kind = "Text", Text = "Clue", Answer = "Cher" }.IsValid);
        Assert.False(new QuestionDocument { Kind = "Text", Text = "Clue" }.IsValid);
        var media = new QuestionDocument { Kind = "Image", Text = "T", Options = ["A", "B", "C", "D"], MediaUrl = "/media/shape.svg" };
        Assert.True(media.IsValid);
        media.MediaUrl = "/media/../secrets";
        Assert.False(media.IsValid);
        media.MediaUrl = "https://example.com/image.svg";
        Assert.False(media.IsValid);
    }
}
