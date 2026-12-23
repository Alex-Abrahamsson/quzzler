using Google.Cloud.Firestore;

namespace Quzzler.Api.Questions;

[FirestoreData]
public sealed class QuestionDocument
{
    [FirestoreProperty("category")]
    public string Category { get; set; } = "";

    [FirestoreProperty("text")]
    public string Text { get; set; } = "";

    [FirestoreProperty("options")]
    public List<string> Options { get; set; } = [];

    [FirestoreProperty("correctIndex")]
    public int CorrectIndex { get; set; }

    [FirestoreProperty("kind")]
    public string Kind { get; set; } = "Choice";

    [FirestoreProperty("correctOrder")]
    public List<int>? CorrectOrder { get; set; }

    [FirestoreProperty("correctNumber")]
    public double? CorrectNumber { get; set; }

    [FirestoreProperty("mediaUrl")]
    public string? MediaUrl { get; set; }

    [FirestoreProperty("answer")]
    public string Answer { get; set; } = "";

    [FirestoreProperty("acceptedAnswers")]
    public List<string> AcceptedAnswers { get; set; } = [];

    public bool IsValid =>
        !string.IsNullOrWhiteSpace(Text) &&
        (Kind switch
        {
            "Choice" => ValidChoices,
            "Text" => ValidTextAnswer,
            "Image" or "Audio" => ValidChoices && MediaUrl is not null &&
                MediaUrl.StartsWith("/media/", StringComparison.Ordinal) &&
                !MediaUrl.Contains("..", StringComparison.Ordinal),
            "Sort" => Options.Count == 4 && CorrectOrder is { Count: 4 } &&
                CorrectOrder.Order().SequenceEqual(new[] { 0, 1, 2, 3 }),
            "Number" => CorrectNumber is { } number && double.IsFinite(number) && Math.Abs(number) <= 1e12,
            _ => false,
        });

    private bool ValidChoices => Options.Count == 4 && CorrectIndex is >= 0 and < 4;

    private bool ValidTextAnswer =>
        !string.IsNullOrWhiteSpace(Answer) && Answer.Length <= 100 &&
        AcceptedAnswers.All(answer => !string.IsNullOrWhiteSpace(answer) && answer.Length <= 100);
}
