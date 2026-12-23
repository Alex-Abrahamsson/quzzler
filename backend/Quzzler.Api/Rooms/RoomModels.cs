namespace Quzzler.Api.Rooms;

public enum RoomState
{
    Waiting,
    RoundIntro,
    Betting,
    Playing,
    Reveal,
    WheelSpinning,
    WheelStopping,
    WheelResult,
    BonusOffer,
    BonusPlaying,
    BonusReveal,
    Finished,
    JeopardyBoard,
    JeopardyReading,
    JeopardyBuzz,
    JeopardyAnswer,
    JeopardyReveal,
}

public sealed record RevealRecord(
    int CorrectIndex, int[] Counts, Dictionary<string, int> Gained,
    Dictionary<string, bool>? Correct = null, Dictionary<string, int>? Bets = null,
    int[]? CorrectOrder = null, double? CorrectNumber = null, Dictionary<string, double>? Numbers = null,
    string? CorrectAnswer = null);

public sealed record QuestionRecord(
    int Index, string Text, string[]? Options, long StartedAt, long EndsAt,
    string Kind = "Choice", string? MediaUrl = null);

public sealed record RoomRecord(
    string Code, string State, long CreatedAt, QuestionRecord? CurrentQuestion = null,
    RoundRecord[]? Rounds = null, int RoundIndex = 0, long? IntroEndsAt = null,
    WheelRecord? Wheel = null, BettingRecord? Betting = null, BonusRecord? Bonus = null,
    Dictionary<string, int>? Lives = null, string[]? EliminationWinners = null, bool SuddenDeath = false,
    string? GameType = null, JeopardyRecord? Jeopardy = null);

public sealed record BettingRecord(int QuestionIndex, string Category, long StartedAt, long EndsAt);

public sealed record BonusRecord(
    string WinnerId, int PointsAtRisk, long StartedAt, long EndsAt,
    int? Delta = null, long? ResultEndsAt = null);

public sealed record WheelRecord(
    string WinnerId, string[] CandidateIds, long StartedAt, long StopDeadlineAt,
    long? StoppedAt = null, long? EndsAt = null, double? StopAngle = null,
    double? EndAngle = null, int? TargetIndex = null, int? Amount = null,
    long? ResultEndsAt = null);

public sealed record RoundRecord(int Index, string Type, int FirstQuestionIndex, int QuestionCount);

public sealed record JeopardyRecord(
    string[] Categories, bool[] UsedCells, string ChooserId, long BoardStartedAt,
    int? SelectedCell = null, string? AnswererId = null, string[]? BuzzedIds = null,
    long? PhaseEndsAt = null, string? LastAnswererId = null, bool? LastAnswerCorrect = null,
    bool? LastAnswerTimedOut = null);

public sealed record RoomSecrets(string HostKey, int? CorrectIndex = null);

public sealed record PlayerRecord(string Id, string Name, long JoinedAt);

public sealed record JoinRoomRequest(string Name);

public sealed record StartRoomRequest(string HostKey, string Mode = "Standard", string GameType = "Quiz");

public sealed record EndRoomRequest(string HostKey);

public sealed record AdvanceRoomRequest(string HostKey, string? ExpectedState = null, long? ExpectedVersion = null);

public sealed record AnswerRequest(
    string PlayerId, int OptionIndex = -1, string? PlayerKey = null,
    int[]? Order = null, double? Number = null, long? QuestionStartedAt = null, string? AnswerText = null);

public sealed record BetRequest(string PlayerId, string PlayerKey, int Amount, long BettingStartedAt);

public sealed record BonusChoiceRequest(string PlayerId, string PlayerKey, bool Accept, long OfferStartedAt);

public sealed record StopWheelRequest(string PlayerId, string PlayerKey, long WheelStartedAt);

public sealed record SelectJeopardyCellRequest(string PlayerId, string PlayerKey, int CellIndex, long BoardStartedAt);

public sealed record JeopardyBuzzRequest(string PlayerId, string PlayerKey, long QuestionStartedAt);

public sealed record AnswerRecord(
    int OptionIndex, long AnsweredAt, bool IsCorrect, int Points, int[]? Order = null, double? Number = null,
    string? AnswerText = null);

public sealed record CreateRoomResponse(string Code, string HostKey);

public sealed record JoinRoomResponse(string Code, string PlayerId, string PlayerKey);
