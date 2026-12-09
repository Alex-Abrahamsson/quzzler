namespace Quzzler.Api.Rooms;

public sealed record Question(string Text, string[] Options, int CorrectIndex);

// Temporary hardcoded bank; replaced by Firestore later.
public static class QuestionBank
{
    public static readonly IReadOnlyList<Question> Questions =
    [
        new("Vad är Sveriges huvudstad?", ["Göteborg", "Stockholm", "Malmö", "Uppsala"], 1),
        new("Hur många ben har en spindel?", ["Sex", "Åtta", "Tio", "Fjorton"], 1),
        new("Vilken planet är närmast solen?", ["Venus", "Mars", "Merkurius", "Jorden"], 2),
        new("Vilket år landade människan på månen?", ["1959", "1969", "1979", "1989"], 1),
    ];
}
