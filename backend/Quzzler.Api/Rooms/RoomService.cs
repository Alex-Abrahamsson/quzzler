using System.Security.Cryptography;
using System.Text;
using Quzzler.Api.Firebase;
using Quzzler.Api.Questions;

namespace Quzzler.Api.Rooms;

public sealed class RoomService(
    RealtimeDatabaseClient database,
    QuestionRepository questionBank,
    IConfiguration configuration)
{
    private const int QuestionSeconds = 20;
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const int CodeLength = 4;
    private const int MaxPlayers = 8;

    public async Task<(string Code, string HostKey)> CreateAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var code = RandomNumberGenerator.GetString(CodeAlphabet, CodeLength);

            if (await database.GetAsync<RoomRecord>($"rooms/{code}", ct) is not null)
            {
                continue;
            }

            var hostKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            var room = new RoomRecord(code, nameof(RoomState.Waiting), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

            await database.SetAsync($"roomSecrets/{code}", new RoomSecrets(hostKey), ct);
            await database.SetAsync($"rooms/{code}", room, ct);
            return (code, hostKey);
        }

        throw new InvalidOperationException("Could not allocate a unique room code.");
    }

    public async Task<StartStatus> StartAsync(string code, string hostKey, CancellationToken ct)
    {
        code = code.Trim().ToUpperInvariant();

        var secrets = await database.GetAsync<RoomSecrets>($"roomSecrets/{code}", ct);
        if (secrets is null)
        {
            return StartStatus.RoomNotFound;
        }

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(secrets.HostKey),
                Encoding.UTF8.GetBytes(hostKey ?? "")))
        {
            return StartStatus.Forbidden;
        }

        var room = await database.GetAsync<RoomRecord>($"rooms/{code}", ct);
        if (room is null)
        {
            return StartStatus.RoomNotFound;
        }

        if (room.State != nameof(RoomState.Waiting))
        {
            return StartStatus.AlreadyStarted;
        }

        var players = await database.GetAsync<Dictionary<string, PlayerRecord>>($"rooms/{code}/players", ct);
        if (players is null || players.Count == 0)
        {
            return StartStatus.NoPlayers;
        }

        var questionCount = configuration.GetValue("Rooms:QuestionsPerGame", 10);
        var questions = await questionBank.PickRandomAsync(questionCount, ct);
        if (questions.Count == 0)
        {
            return StartStatus.NoQuestions;
        }

        var updates = QuestionUpdates(code, 0, questions[0]);
        updates[$"roomSecrets/{code}/questions"] = questions;
        updates[$"rooms/{code}/questionCount"] = questions.Count;
        await database.UpdateAsync("", updates, ct);

        return StartStatus.Started;
    }

    public async Task<AdvanceStatus> AdvanceAsync(string code, string hostKey, CancellationToken ct)
    {
        code = code.Trim().ToUpperInvariant();

        var secrets = await database.GetAsync<RoomSecrets>($"roomSecrets/{code}", ct);
        if (secrets is null)
        {
            return AdvanceStatus.RoomNotFound;
        }

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(secrets.HostKey),
                Encoding.UTF8.GetBytes(hostKey ?? "")))
        {
            return AdvanceStatus.Forbidden;
        }

        var room = await database.GetAsync<RoomRecord>($"rooms/{code}", ct);
        if (room is null)
        {
            return AdvanceStatus.RoomNotFound;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        if (room.State == nameof(RoomState.Playing) && room.CurrentQuestion is { } question)
        {
            var players = await database.GetAsync<Dictionary<string, PlayerRecord>>($"rooms/{code}/players", ct) ?? [];
            var answers = await database.GetAsync<Dictionary<string, AnswerRecord>>($"roomSecrets/{code}/answers", ct) ?? [];

            if (now < question.EndsAt && answers.Count < players.Count)
            {
                return AdvanceStatus.NotReady;
            }

            var scores = await database.GetAsync<Dictionary<string, int>>($"rooms/{code}/scores", ct) ?? [];
            var counts = new int[question.Options.Length];
            var gained = new Dictionary<string, int>();

            foreach (var playerId in players.Keys)
            {
                var points = 0;
                if (answers.TryGetValue(playerId, out var answer))
                {
                    counts[answer.OptionIndex]++;
                    points = answer.Points;
                }

                gained[playerId] = points;
                scores[playerId] = scores.GetValueOrDefault(playerId) + points;
            }

            await database.UpdateAsync("", new Dictionary<string, object?>
            {
                [$"rooms/{code}/state"] = nameof(RoomState.Reveal),
                [$"rooms/{code}/scores"] = scores,
                [$"rooms/{code}/reveal"] = new RevealRecord(secrets.CorrectIndex ?? -1, counts, gained),
            }, ct);

            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.Reveal) && room.CurrentQuestion is { } previous)
        {
            var next = previous.Index + 1;
            var nextQuestion = await database.GetAsync<Question>($"roomSecrets/{code}/questions/{next}", ct);

            if (nextQuestion is null)
            {
                await database.UpdateAsync("", new Dictionary<string, object?>
                {
                    [$"rooms/{code}/state"] = nameof(RoomState.Finished),
                    [$"rooms/{code}/currentQuestion"] = null,
                    [$"rooms/{code}/reveal"] = null,
                    [$"rooms/{code}/answered"] = null,
                    [$"roomSecrets/{code}/answers"] = null,
                }, ct);
            }
            else
            {
                await database.UpdateAsync("", QuestionUpdates(code, next, nextQuestion), ct);
            }

            return AdvanceStatus.Advanced;
        }

        return AdvanceStatus.InvalidState;
    }

    public async Task<RestartStatus> RestartAsync(string code, string hostKey, CancellationToken ct)
    {
        code = code.Trim().ToUpperInvariant();

        var secrets = await database.GetAsync<RoomSecrets>($"roomSecrets/{code}", ct);
        if (secrets is null)
        {
            return RestartStatus.RoomNotFound;
        }

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(secrets.HostKey),
                Encoding.UTF8.GetBytes(hostKey ?? "")))
        {
            return RestartStatus.Forbidden;
        }

        var state = await database.GetAsync<string>($"rooms/{code}/state", ct);
        if (state is null)
        {
            return RestartStatus.RoomNotFound;
        }

        if (state != nameof(RoomState.Finished))
        {
            return RestartStatus.NotFinished;
        }

        // Same room and players, back to the lobby with a clean scoreboard.
        await database.UpdateAsync("", new Dictionary<string, object?>
        {
            [$"rooms/{code}/state"] = nameof(RoomState.Waiting),
            [$"rooms/{code}/scores"] = null,
            [$"rooms/{code}/currentQuestion"] = null,
            [$"rooms/{code}/reveal"] = null,
            [$"rooms/{code}/answered"] = null,
            [$"rooms/{code}/createdAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            [$"roomSecrets/{code}/answers"] = null,
            [$"roomSecrets/{code}/correctIndex"] = null,
            [$"roomSecrets/{code}/questions"] = null,
            [$"rooms/{code}/questionCount"] = null,
        }, ct);

        return RestartStatus.Restarted;
    }

    private static Dictionary<string, object?> QuestionUpdates(string code, int index, Question question)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        return new Dictionary<string, object?>
        {
            [$"roomSecrets/{code}/correctIndex"] = question.CorrectIndex,
            [$"roomSecrets/{code}/answers"] = null,
            [$"rooms/{code}/currentQuestion"] = new QuestionRecord(
                index,
                question.Text,
                question.Options,
                now,
                now + QuestionSeconds * 1000L),
            [$"rooms/{code}/state"] = nameof(RoomState.Playing),
            [$"rooms/{code}/answered"] = null,
            [$"rooms/{code}/reveal"] = null,
        };
    }

    public async Task<AnswerStatus> AnswerAsync(
        string code, string playerId, int optionIndex, CancellationToken ct)
    {
        code = code.Trim().ToUpperInvariant();

        var room = await database.GetAsync<RoomRecord>($"rooms/{code}", ct);
        if (room is null)
        {
            return AnswerStatus.RoomNotFound;
        }

        var question = room.CurrentQuestion;
        if (room.State != nameof(RoomState.Playing) || question is null)
        {
            return AnswerStatus.NotPlaying;
        }

        if (optionIndex < 0 || optionIndex >= question.Options.Length)
        {
            return AnswerStatus.InvalidOption;
        }

        if (string.IsNullOrWhiteSpace(playerId) ||
            await database.GetAsync<PlayerRecord>($"rooms/{code}/players/{playerId}", ct) is null)
        {
            return AnswerStatus.PlayerNotFound;
        }

        var answerPath = $"roomSecrets/{code}/answers/{playerId}";
        if (await database.GetAsync<AnswerRecord>(answerPath, ct) is not null)
        {
            return AnswerStatus.AlreadyAnswered;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (now > question.EndsAt)
        {
            return AnswerStatus.TooLate;
        }

        var correctIndex = await database.GetAsync<int?>($"roomSecrets/{code}/correctIndex", ct);
        var isCorrect = correctIndex == optionIndex;
        var remaining = (double)(question.EndsAt - now) / (question.EndsAt - question.StartedAt);
        var points = isCorrect ? 500 + (int)Math.Round(500 * remaining) : 0;

        await database.UpdateAsync("", new Dictionary<string, object?>
        {
            [answerPath] = new AnswerRecord(optionIndex, now, isCorrect, points),
            [$"rooms/{code}/answered/{playerId}"] = true,
        }, ct);

        return AnswerStatus.Accepted;
    }

    public async Task<JoinResult> JoinAsync(string code, string name, CancellationToken ct)
    {
        code = code.Trim().ToUpperInvariant();

        var room = await database.GetAsync<RoomRecord>($"rooms/{code}", ct);
        if (room is null)
        {
            return JoinResult.RoomNotFound;
        }

        if (room.State != nameof(RoomState.Waiting))
        {
            return JoinResult.AlreadyStarted;
        }

        var players = await database.GetAsync<Dictionary<string, PlayerRecord>>($"rooms/{code}/players", ct);
        if (players?.Count >= MaxPlayers)
        {
            return JoinResult.RoomFull;
        }

        var player = new PlayerRecord(
            Guid.NewGuid().ToString("N"),
            name.Trim(),
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        await database.SetAsync($"rooms/{code}/players/{player.Id}", player, ct);
        return JoinResult.Joined(code, player.Id);
    }
}

public sealed record JoinResult(JoinStatus Status, string? Code = null, string? PlayerId = null)
{
    public static JoinResult RoomNotFound { get; } = new(JoinStatus.RoomNotFound);
    public static JoinResult AlreadyStarted { get; } = new(JoinStatus.AlreadyStarted);
    public static JoinResult RoomFull { get; } = new(JoinStatus.RoomFull);

    public static JoinResult Joined(string code, string playerId) => new(JoinStatus.Joined, code, playerId);
}

public enum RestartStatus
{
    Restarted,
    RoomNotFound,
    Forbidden,
    NotFinished,
}

public enum AdvanceStatus
{
    Advanced,
    RoomNotFound,
    Forbidden,
    NotReady,
    InvalidState,
}

public enum AnswerStatus
{
    Accepted,
    RoomNotFound,
    PlayerNotFound,
    NotPlaying,
    InvalidOption,
    AlreadyAnswered,
    TooLate,
}

public enum StartStatus
{
    Started,
    RoomNotFound,
    Forbidden,
    AlreadyStarted,
    NoPlayers,
    NoQuestions,
}

public enum JoinStatus
{
    Joined,
    RoomNotFound,
    AlreadyStarted,
    RoomFull,
}
