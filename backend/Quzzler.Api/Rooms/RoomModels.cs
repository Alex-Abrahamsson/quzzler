namespace Quzzler.Api.Rooms;

public enum RoomState
{
    Waiting,
    Playing,
    Reveal,
    Finished,
}

public sealed record RevealRecord(int CorrectIndex, int[] Counts, Dictionary<string, int> Gained);

public sealed record QuestionRecord(int Index, string Text, string[] Options, long StartedAt, long EndsAt);

public sealed record RoomRecord(string Code, string State, long CreatedAt, QuestionRecord? CurrentQuestion = null);

public sealed record RoomSecrets(string HostKey, int? CorrectIndex = null);

public sealed record PlayerRecord(string Id, string Name, long JoinedAt);

public sealed record JoinRoomRequest(string Name);

public sealed record StartRoomRequest(string HostKey);

public sealed record AnswerRequest(string PlayerId, int OptionIndex);

public sealed record AnswerRecord(int OptionIndex, long AnsweredAt, bool IsCorrect, int Points);

public sealed record CreateRoomResponse(string Code, string HostKey);

public sealed record JoinRoomResponse(string Code, string PlayerId);
