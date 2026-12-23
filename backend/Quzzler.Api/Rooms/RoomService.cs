using System.Security.Cryptography;
using System.Text;
using Quzzler.Api.Firebase;
using Quzzler.Api.Questions;

namespace Quzzler.Api.Rooms;

public sealed partial class RoomService(
    RealtimeDatabaseClient database,
    QuestionRepository questionBank,
    IConfiguration configuration)
{
    private const int QuestionSeconds = 20;
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const int CodeLength = 4;
    private const int MaxPlayers = 8;
    private const int IntroSeconds = 6;
    // Serialize room changes within one API instance, without retaining a lock per room.
    private static readonly SemaphoreSlim[] RoomLocks =
        Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    private static async Task<T> InRoomAsync<T>(
        string code, Func<string, Task<T>> action, CancellationToken ct)
    {
        code = code.Trim().ToUpperInvariant();
        var gate = RoomLocks[StringComparer.Ordinal.GetHashCode(code) & 63];
        await gate.WaitAsync(ct);
        try
        {
            return await action(code);
        }
        finally
        {
            gate.Release();
        }
    }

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

    public Task<StartStatus> StartAsync(
        string code, string hostKey, string mode, string gameType, CancellationToken ct) =>
        InRoomAsync(code, normalized => StartCoreAsync(normalized, hostKey, mode, gameType, ct), ct);

    private async Task<StartStatus> StartCoreAsync(
        string code, string hostKey, string mode, string gameType, CancellationToken ct)
    {
        if (gameType is not ("Quiz" or "Jeopardy"))
        {
            return StartStatus.InvalidGameType;
        }

        if (!Enum.TryParse<GameMode>(mode, out var gameMode) || gameMode.ToString() != mode ||
            !Enum.IsDefined(gameMode))
        {
            return StartStatus.InvalidMode;
        }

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
        if (gameType == "Jeopardy")
        {
            var jeopardy = await questionBank.PickJeopardyBoardAsync(ct);
            if (jeopardy is null) return StartStatus.NoJeopardyQuestions;

            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var chooser = players.Keys.ElementAt(RandomNumberGenerator.GetInt32(players.Count));
            var board = new JeopardyRecord(
                jeopardy.Categories, new bool[JeopardyRules.CellCount], chooser, now);
            var jeopardyUpdates = new Dictionary<string, object?>
            {
                [$"rooms/{code}/state"] = nameof(RoomState.JeopardyBoard),
                [$"rooms/{code}/gameType"] = gameType,
                [$"rooms/{code}/jeopardy"] = board,
                [$"rooms/{code}/questionCount"] = JeopardyRules.CellCount,
                [$"rooms/{code}/scores"] = players.Keys.ToDictionary(id => id, _ => 0),
                [$"rooms/{code}/currentQuestion"] = null,
                [$"rooms/{code}/rounds"] = null,
                [$"rooms/{code}/roundIndex"] = null,
                [$"rooms/{code}/answered"] = null,
                [$"rooms/{code}/reveal"] = null,
                [$"roomSecrets/{code}/questions"] = null,
                [$"roomSecrets/{code}/answers"] = null,
                [$"roomSecrets/{code}/correctIndex"] = null,
                [$"roomSecrets/{code}/correctAnswer"] = null,
                [$"roomSecrets/{code}/acceptedAnswers"] = null,
                [$"roomSecrets/{code}/jeopardyQuestions"] = jeopardy.Questions
                    .Select((question, index) => (question, index))
                    .ToDictionary(item => item.index.ToString(), item => item.question),
            };
            await database.UpdateAsync("", jeopardyUpdates, ct);
            return StartStatus.Started;
        }

        if (mode == "Elimination" && players.Count < 2) return StartStatus.NoOpponents;

        var questionCount = mode == "Final" ? 1 : configuration.GetValue("Rooms:QuestionsPerGame", 10);
        var kind = mode is "Sort" or "Number" or "Image" or "Audio" ? mode : "Choice";
        var pool = await questionBank.PickRandomAsync(
            mode is "DoubleOrNothing" or "Mixed" ? questionCount * 2 : questionCount, ct, kind);
        var questions = pool.Take(questionCount).ToArray();
        if (questions.Length == 0)
        {
            return StartStatus.NoQuestions;
        }

        var rounds = RoundRules.Build(Enum.Parse<GameMode>(mode), questions.Length);
        var bonusIndexes = rounds.Where(round => round.Type == nameof(GameMode.DoubleOrNothing))
            .SelectMany(round => Enumerable.Range(round.FirstQuestionIndex, round.QuestionCount)).ToArray();
        if (pool.Count < questions.Length + bonusIndexes.Length) return StartStatus.NoBonusQuestions;
        var bonusQuestions = bonusIndexes.Select((index, offset) => (index, question: pool[questions.Length + offset]))
            .ToDictionary(item => item.index.ToString(), item => item.question);
        var updates = IntroUpdates(code, rounds[0]);
        updates[$"rooms/{code}/gameType"] = gameType;
        updates[$"rooms/{code}/jeopardy"] = null;
        updates[$"roomSecrets/{code}/jeopardyQuestions"] = null;
        updates[$"roomSecrets/{code}/correctAnswer"] = null;
        updates[$"roomSecrets/{code}/acceptedAnswers"] = null;
        updates[$"roomSecrets/{code}/questions"] = questions;
        updates[$"roomSecrets/{code}/bonusQuestions"] = bonusQuestions.Count == 0 ? null : bonusQuestions;
        updates[$"rooms/{code}/questionCount"] = questions.Length;
        updates[$"rooms/{code}/rounds"] = rounds;
        if (mode == "Final")
            updates[$"rooms/{code}/scores"] = players.Keys.ToDictionary(id => id, _ => 1000);
        if (mode == "Elimination")
            updates[$"rooms/{code}/lives"] = players.Keys.ToDictionary(id => id, _ => 2);
        await database.UpdateAsync("", updates, ct);

        return StartStatus.Started;
    }

    public Task<AdvanceStatus> AdvanceAsync(
        string code, string hostKey, string? expectedState, long? expectedVersion, CancellationToken ct) =>
        InRoomAsync(code, normalized => AdvanceCoreAsync(normalized, hostKey, expectedState, expectedVersion, ct), ct);

    private async Task<AdvanceStatus> AdvanceCoreAsync(
        string code, string hostKey, string? expectedState, long? expectedVersion, CancellationToken ct)
    {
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

        if (expectedState is not null &&
            (room.State != expectedState ||
             (room.CurrentQuestion?.StartedAt ?? room.Betting?.StartedAt ?? room.IntroEndsAt) != expectedVersion))
        {
            return AdvanceStatus.Stale;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (room.GameType == "Jeopardy" &&
            room.State is nameof(RoomState.JeopardyReading) or nameof(RoomState.JeopardyBuzz) or
                nameof(RoomState.JeopardyAnswer) or nameof(RoomState.JeopardyReveal))
        {
            return await AdvanceJeopardyAsync(code, room, now, ct);
        }

        if (room.State == nameof(RoomState.RoundIntro))
        {
            if (room.IntroEndsAt is not { } introEndsAt ||
                room.Rounds is not { } rounds || room.RoundIndex >= rounds.Length)
            {
                return AdvanceStatus.InvalidState;
            }

            if (now < introEndsAt)
            {
                return AdvanceStatus.NotReady;
            }

            var index = rounds[room.RoundIndex].FirstQuestionIndex;
            var firstQuestion = await database.GetAsync<Question>($"roomSecrets/{code}/questions/{index}", ct)
                ?? throw new InvalidOperationException("The round's first question is missing.");
            await database.UpdateAsync("", PrepareQuestionUpdates(code, index, firstQuestion, rounds[room.RoundIndex].Type), ct);
            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.Betting) && room.Betting is { } betting)
        {
            var players = await database.GetAsync<Dictionary<string, PlayerRecord>>($"rooms/{code}/players", ct) ?? [];
            var bets = await database.GetAsync<Dictionary<string, int>>($"roomSecrets/{code}/bets", ct) ?? [];
            if (now < betting.EndsAt && players.Keys.Any(id => !bets.ContainsKey(id))) return AdvanceStatus.NotReady;
            var finalQuestion = await database.GetAsync<Question>($"roomSecrets/{code}/questions/{betting.QuestionIndex}", ct)
                ?? throw new InvalidOperationException("Final question is missing.");
            await database.UpdateAsync("", QuestionUpdates(code, betting.QuestionIndex, finalQuestion), ct);
            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.BonusOffer) && room.Bonus is { } offered)
        {
            if (now < offered.EndsAt) return AdvanceStatus.NotReady;
            await NextQuestionAsync(code, room, ct);
            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.BonusPlaying) && room.CurrentQuestion is { } bonusQuestion &&
            room.Bonus is { } bonus)
        {
            var answer = await database.GetAsync<AnswerRecord>($"roomSecrets/{code}/answers/{bonus.WinnerId}", ct);
            if (now < bonusQuestion.EndsAt && answer is null) return AdvanceStatus.NotReady;
            var scores = await database.GetAsync<Dictionary<string, int>>($"rooms/{code}/scores", ct) ?? [];
            var delta = RiskRules.BonusDelta(bonus, answer);
            scores[bonus.WinnerId] = scores.GetValueOrDefault(bonus.WinnerId) + delta;
            var counts = new int[bonusQuestion.Options?.Length ?? 0];
            if (answer is not null) counts[answer.OptionIndex] = 1;
            await database.UpdateAsync("", new Dictionary<string, object?>
            {
                [$"rooms/{code}/state"] = nameof(RoomState.BonusReveal),
                [$"rooms/{code}/scores"] = scores,
                [$"rooms/{code}/bonus"] = bonus with { Delta = delta, ResultEndsAt = now + 5000 },
                [$"rooms/{code}/reveal"] = new RevealRecord(secrets.CorrectIndex ?? -1, counts,
                    new() { [bonus.WinnerId] = delta }, new() { [bonus.WinnerId] = answer?.IsCorrect == true }),
            }, ct);
            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.BonusReveal))
        {
            if (room.Bonus?.ResultEndsAt is not { } deadline) return AdvanceStatus.InvalidState;
            if (now < deadline) return AdvanceStatus.NotReady;
            await NextQuestionAsync(code, room, ct);
            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.Playing) && room.CurrentQuestion is { } question)
        {
            var players = await database.GetAsync<Dictionary<string, PlayerRecord>>($"rooms/{code}/players", ct) ?? [];
            var answers = await database.GetAsync<Dictionary<string, AnswerRecord>>($"roomSecrets/{code}/answers", ct) ?? [];
            var eligible = players.Keys.Where(id => room.Lives is null || room.Lives.GetValueOrDefault(id) > 0).ToArray();

            if (now < question.EndsAt && eligible.Any(id => !answers.ContainsKey(id)))
            {
                return AdvanceStatus.NotReady;
            }

            var scores = await database.GetAsync<Dictionary<string, int>>($"rooms/{code}/scores", ct) ?? [];
            var counts = new int[question.Options?.Length ?? 0];
            var roundType = room.Rounds?[room.RoundIndex].Type ?? nameof(GameMode.Standard);
            var bets = roundType == nameof(GameMode.Final)
                ? await database.GetAsync<Dictionary<string, int>>($"roomSecrets/{code}/bets", ct) ?? []
                : null;
            var gained = bets is not null ? RiskRules.WagerScore(players.Keys, answers, bets)
                : RoundRules.Score(roundType, players.Keys, answers);
            var correct = players.Keys.ToDictionary(id => id, id => answers.TryGetValue(id, out var answer) && answer.IsCorrect);
            var correctOrder = question.Kind == "Sort"
                ? await database.GetAsync<int[]>($"roomSecrets/{code}/correctOrder", ct) : null;
            var correctNumber = question.Kind == "Number"
                ? await database.GetAsync<double?>($"roomSecrets/{code}/correctNumber", ct) : null;
            if (question.Kind == "Number")
            {
                correct = FormatRules.Nearest(players.Keys, answers,
                    correctNumber ?? throw new InvalidOperationException("Numeric answer is missing."));
                gained = correct.ToDictionary(player => player.Key, player => player.Value ? 1000 : 0);
            }
            LifeResult? lifeResult = null;
            if (room.Lives is not null)
            {
                var round = room.Rounds![room.RoundIndex];
                lifeResult = LifeRules.Reveal(room.Lives, correct,
                    question.Index + 1 == round.FirstQuestionIndex + round.QuestionCount, room.SuddenDeath);
                if (lifeResult.Winners is { } winners)
                    foreach (var id in winners) gained[id] += 1000;
            }

            foreach (var playerId in players.Keys)
            {
                if (answers.TryGetValue(playerId, out var answer) && answer.OptionIndex >= 0)
                {
                    counts[answer.OptionIndex]++;
                }

                scores[playerId] = scores.GetValueOrDefault(playerId) + gained[playerId];
            }

            var revealUpdates = new Dictionary<string, object?>
            {
                [$"rooms/{code}/state"] = nameof(RoomState.Reveal),
                [$"rooms/{code}/scores"] = scores,
                [$"rooms/{code}/reveal"] = new RevealRecord(secrets.CorrectIndex ?? -1, counts, gained, correct,
                    bets is null ? null : players.Keys.ToDictionary(id => id, id => bets.GetValueOrDefault(id)),
                    correctOrder, correctNumber, question.Kind == "Number"
                        ? answers.Where(answer => answer.Value.Number is not null)
                            .ToDictionary(answer => answer.Key, answer => answer.Value.Number!.Value) : null),
            };
            if (lifeResult is not null)
            {
                revealUpdates[$"rooms/{code}/lives"] = lifeResult.Lives;
                revealUpdates[$"rooms/{code}/suddenDeath"] = lifeResult.SuddenDeath;
                revealUpdates[$"rooms/{code}/eliminationWinners"] = lifeResult.Winners;
            }
            await database.UpdateAsync("", revealUpdates, ct);

            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.WheelSpinning) && room.Wheel is { } spinning)
        {
            if (now < spinning.StopDeadlineAt) return AdvanceStatus.NotReady;
            await StopWheelUpdatesAsync(code, spinning, now, ct);
            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.WheelStopping) && room.Wheel is { EndsAt: { } endsAt } stopping)
        {
            if (now < endsAt) return AdvanceStatus.NotReady;
            var scores = await database.GetAsync<Dictionary<string, int>>($"rooms/{code}/scores", ct) ?? [];
            var amount = WheelRules.Transfer(stopping, scores);
            await database.UpdateAsync("", new Dictionary<string, object?>
            {
                [$"rooms/{code}/state"] = nameof(RoomState.WheelResult),
                [$"rooms/{code}/scores"] = scores,
                [$"rooms/{code}/wheel"] = stopping with { Amount = amount, ResultEndsAt = now + 5000 },
            }, ct);
            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.WheelResult) &&
            room.Wheel?.ResultEndsAt is { } resultEndsAt && now < resultEndsAt)
        {
            return AdvanceStatus.NotReady;
        }

        if ((room.State == nameof(RoomState.Reveal) || room.State == nameof(RoomState.WheelResult)) &&
            room.CurrentQuestion is not null)
        {
            if (room.State == nameof(RoomState.Reveal) &&
                room.Rounds?[room.RoundIndex].Type == nameof(GameMode.PointThief))
            {
                var players = await database.GetAsync<Dictionary<string, PlayerRecord>>($"rooms/{code}/players", ct) ?? [];
                var answers = await database.GetAsync<Dictionary<string, AnswerRecord>>($"roomSecrets/{code}/answers", ct) ?? [];
                var wheel = WheelRules.Create(players, answers, now);
                if (wheel is not null)
                {
                    await database.UpdateAsync("", new Dictionary<string, object?>
                    {
                        [$"rooms/{code}/state"] = nameof(RoomState.WheelSpinning),
                        [$"rooms/{code}/wheel"] = wheel,
                    }, ct);
                    return AdvanceStatus.Advanced;
                }
            }

            if (room.State == nameof(RoomState.Reveal) &&
                room.Rounds?[room.RoundIndex].Type == nameof(GameMode.DoubleOrNothing))
            {
                var players = await database.GetAsync<Dictionary<string, PlayerRecord>>($"rooms/{code}/players", ct) ?? [];
                var answers = await database.GetAsync<Dictionary<string, AnswerRecord>>($"roomSecrets/{code}/answers", ct) ?? [];
                var reveal = await database.GetAsync<RevealRecord>($"rooms/{code}/reveal", ct)
                    ?? throw new InvalidOperationException("Question reveal is missing.");
                var offer = RiskRules.Offer(players.Keys, answers, reveal.Gained, now);
                if (offer is not null)
                {
                    await database.UpdateAsync("", new Dictionary<string, object?>
                    {
                        [$"rooms/{code}/state"] = nameof(RoomState.BonusOffer),
                        [$"rooms/{code}/bonus"] = offer,
                    }, ct);
                    return AdvanceStatus.Advanced;
                }
            }

            await NextQuestionAsync(code, room, ct);
            return AdvanceStatus.Advanced;
        }

        return AdvanceStatus.InvalidState;
    }

    public Task<StopWheelStatus> StopWheelAsync(
        string code, string playerId, string playerKey, long wheelStartedAt, CancellationToken ct) =>
        InRoomAsync(code, normalized => StopWheelCoreAsync(normalized, playerId, playerKey, wheelStartedAt, ct), ct);

    private async Task<StopWheelStatus> StopWheelCoreAsync(
        string code, string playerId, string playerKey, long wheelStartedAt, CancellationToken ct)
    {
        var room = await database.GetAsync<RoomRecord>($"rooms/{code}", ct);
        if (room is null) return StopWheelStatus.RoomNotFound;
        if (room.State != nameof(RoomState.WheelSpinning) || room.Wheel is not { } wheel ||
            wheel.StartedAt != wheelStartedAt)
            return StopWheelStatus.NotSpinning;
        if (playerId != wheel.WinnerId || !await HasPlayerKeyAsync(code, playerId, playerKey, ct))
            return StopWheelStatus.Forbidden;

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (now >= wheel.StopDeadlineAt) return StopWheelStatus.TooLate;
        await StopWheelUpdatesAsync(code, wheel, now, ct);
        return StopWheelStatus.Stopped;
    }

    private Task StopWheelUpdatesAsync(string code, WheelRecord wheel, long now, CancellationToken ct) =>
        database.UpdateAsync("", new Dictionary<string, object?>
        {
            [$"rooms/{code}/state"] = nameof(RoomState.WheelStopping),
            [$"rooms/{code}/wheel"] = WheelRules.Stop(
                wheel, now, RandomNumberGenerator.GetInt32(wheel.CandidateIds.Length)),
        }, ct);

    public Task<RestartStatus> RestartAsync(string code, string hostKey, CancellationToken ct) =>
        InRoomAsync(code, normalized => RestartCoreAsync(normalized, hostKey, ct), ct);

    public Task<EndStatus> EndAsync(string code, string hostKey, CancellationToken ct) =>
        InRoomAsync(code, normalized => EndCoreAsync(normalized, hostKey, ct), ct);

    private async Task<EndStatus> EndCoreAsync(string code, string hostKey, CancellationToken ct)
    {
        var secrets = await database.GetAsync<RoomSecrets>($"roomSecrets/{code}", ct);
        if (secrets is null) return EndStatus.RoomNotFound;

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(secrets.HostKey),
                Encoding.UTF8.GetBytes(hostKey ?? "")))
            return EndStatus.Forbidden;

        var state = await database.GetAsync<string>($"rooms/{code}/state", ct);
        if (state is null) return EndStatus.RoomNotFound;
        if (state == nameof(RoomState.Waiting)) return EndStatus.NotInProgress;

        await database.UpdateAsync("", LobbyResetUpdates(code), ct);
        return EndStatus.Ended;
    }

    private async Task<RestartStatus> RestartCoreAsync(string code, string hostKey, CancellationToken ct)
    {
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

        await database.UpdateAsync("", LobbyResetUpdates(code), ct);

        return RestartStatus.Restarted;
    }

    private static Dictionary<string, object?> LobbyResetUpdates(string code) => new()
        {
            [$"rooms/{code}/state"] = nameof(RoomState.Waiting),
            [$"rooms/{code}/scores"] = null,
            [$"rooms/{code}/currentQuestion"] = null,
            [$"rooms/{code}/reveal"] = null,
            [$"rooms/{code}/answered"] = null,
            [$"rooms/{code}/createdAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            [$"roomSecrets/{code}/answers"] = null,
            [$"roomSecrets/{code}/correctIndex"] = null,
            [$"roomSecrets/{code}/correctAnswer"] = null,
            [$"roomSecrets/{code}/acceptedAnswers"] = null,
            [$"roomSecrets/{code}/questions"] = null,
            [$"rooms/{code}/questionCount"] = null,
            [$"rooms/{code}/rounds"] = null,
            [$"rooms/{code}/roundIndex"] = null,
            [$"rooms/{code}/introEndsAt"] = null,
            [$"rooms/{code}/wheel"] = null,
            [$"rooms/{code}/bonus"] = null,
            [$"rooms/{code}/betting"] = null,
            [$"rooms/{code}/betPlaced"] = null,
            [$"roomSecrets/{code}/bets"] = null,
            [$"roomSecrets/{code}/bonusQuestions"] = null,
            [$"roomSecrets/{code}/correctOrder"] = null,
            [$"roomSecrets/{code}/correctNumber"] = null,
            [$"rooms/{code}/lives"] = null,
            [$"rooms/{code}/eliminationWinners"] = null,
            [$"rooms/{code}/suddenDeath"] = null,
            [$"rooms/{code}/gameType"] = null,
            [$"rooms/{code}/jeopardy"] = null,
            [$"roomSecrets/{code}/jeopardyQuestions"] = null,
        };

    private static Dictionary<string, object?> IntroUpdates(string code, RoundRecord round) => new()
    {
        [$"rooms/{code}/state"] = nameof(RoomState.RoundIntro),
        [$"rooms/{code}/roundIndex"] = round.Index,
        [$"rooms/{code}/introEndsAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + IntroSeconds * 1000L,
        [$"rooms/{code}/currentQuestion"] = null,
        [$"rooms/{code}/answered"] = null,
        [$"rooms/{code}/reveal"] = null,
        [$"roomSecrets/{code}/answers"] = null,
        [$"roomSecrets/{code}/correctIndex"] = null,
        [$"roomSecrets/{code}/correctAnswer"] = null,
        [$"roomSecrets/{code}/acceptedAnswers"] = null,
        [$"rooms/{code}/wheel"] = null,
        [$"rooms/{code}/bonus"] = null,
        [$"rooms/{code}/betting"] = null,
        [$"rooms/{code}/betPlaced"] = null,
        [$"roomSecrets/{code}/bets"] = null,
    };

    private static Dictionary<string, object?> QuestionUpdates(string code, int index, Question question)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        return new Dictionary<string, object?>
        {
            [$"roomSecrets/{code}/correctIndex"] = question.CorrectIndex,
            [$"roomSecrets/{code}/correctOrder"] = question.CorrectOrder,
            [$"roomSecrets/{code}/correctNumber"] = question.CorrectNumber,
            [$"roomSecrets/{code}/answers"] = null,
            [$"roomSecrets/{code}/correctAnswer"] = null,
            [$"roomSecrets/{code}/acceptedAnswers"] = null,
            [$"rooms/{code}/currentQuestion"] = new QuestionRecord(
                index,
                question.Text,
                question.Options,
                now,
                now + QuestionSeconds * 1000L, question.Kind, question.MediaUrl),
            [$"rooms/{code}/state"] = nameof(RoomState.Playing),
            [$"rooms/{code}/introEndsAt"] = null,
            [$"rooms/{code}/answered"] = null,
            [$"rooms/{code}/reveal"] = null,
            [$"rooms/{code}/wheel"] = null,
            [$"rooms/{code}/bonus"] = null,
            [$"rooms/{code}/betting"] = null,
        };
    }

    public Task<AnswerStatus> AnswerAsync(
        string code, AnswerRequest request, CancellationToken ct)
    {
        var receivedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return InRoomAsync(code, normalized => AnswerCoreAsync(normalized, request, receivedAt, ct), ct);
    }

    private async Task<AnswerStatus> AnswerCoreAsync(
        string code, AnswerRequest request, long receivedAt, CancellationToken ct)
    {
        var playerId = request.PlayerId;
        var optionIndex = request.OptionIndex;
        var room = await database.GetAsync<RoomRecord>($"rooms/{code}", ct);
        if (room is null)
        {
            return AnswerStatus.RoomNotFound;
        }

        var question = room.CurrentQuestion;
        var jeopardyAnswer = room.State == nameof(RoomState.JeopardyAnswer);
        if (room.State is not (nameof(RoomState.Playing) or nameof(RoomState.BonusPlaying) or nameof(RoomState.JeopardyAnswer)) || question is null)
        {
            return AnswerStatus.NotPlaying;
        }

        if (!FormatRules.ValidAnswer(question, request))
        {
            return AnswerStatus.InvalidOption;
        }
        if ((request.QuestionStartedAt is { } version && version != question.StartedAt) ||
            (jeopardyAnswer && request.QuestionStartedAt is null) ||
            (question.Kind is "Sort" or "Number" && request.QuestionStartedAt is null))
            return AnswerStatus.Stale;

        if (string.IsNullOrWhiteSpace(playerId) ||
            await database.GetAsync<PlayerRecord>($"rooms/{code}/players/{playerId}", ct) is null)
        {
            return AnswerStatus.PlayerNotFound;
        }

        if (room.Lives is not null && room.Lives.GetValueOrDefault(playerId) == 0) return AnswerStatus.Eliminated;
        if ((room.State == nameof(RoomState.BonusPlaying) || question.Kind != "Choice" || room.Lives is not null ||
             room.Rounds?[room.RoundIndex].Type == nameof(GameMode.Final)) &&
            (!await HasPlayerKeyAsync(code, playerId, request.PlayerKey, ct) ||
             (room.State == nameof(RoomState.BonusPlaying) && room.Bonus?.WinnerId != playerId)))
            return AnswerStatus.Forbidden;

        var answerPath = $"roomSecrets/{code}/answers/{playerId}";
        if (await database.GetAsync<AnswerRecord>(answerPath, ct) is not null)
        {
            return AnswerStatus.AlreadyAnswered;
        }

        var now = receivedAt;
        if (now < question.StartedAt || now >= question.EndsAt)
        {
            return AnswerStatus.TooLate;
        }

        if (jeopardyAnswer)
        {
            if (room.Jeopardy?.AnswererId != playerId ||
                !await HasPlayerKeyAsync(code, playerId, request.PlayerKey, ct))
                return AnswerStatus.Forbidden;

            return await AnswerJeopardyAsync(code, room, question, playerId, request, now, ct);
        }

        var correctIndex = await database.GetAsync<int?>($"roomSecrets/{code}/correctIndex", ct);
        var isCorrect = correctIndex == optionIndex;
        if (question.Kind == "Sort")
        {
            var order = await database.GetAsync<int[]>($"roomSecrets/{code}/correctOrder", ct)
                ?? throw new InvalidOperationException("Sort answer is missing.");
            isCorrect = request.Order!.SequenceEqual(order);
        }
        if (question.Kind == "Number") isCorrect = false;
        var remaining = (double)(question.EndsAt - now) / (question.EndsAt - question.StartedAt);
        var points = isCorrect ? 500 + (int)Math.Round(500 * remaining) : 0;

        await database.UpdateAsync("", new Dictionary<string, object?>
        {
            [answerPath] = new AnswerRecord(optionIndex, now, isCorrect, points, request.Order, request.Number),
            [$"rooms/{code}/answered/{playerId}"] = true,
        }, ct);

        return AnswerStatus.Accepted;
    }

    public Task<JoinResult> JoinAsync(string code, string name, CancellationToken ct) =>
        InRoomAsync(code, normalized => JoinCoreAsync(normalized, name, ct), ct);

    private async Task<JoinResult> JoinCoreAsync(string code, string name, CancellationToken ct)
    {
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

        var playerKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        await database.UpdateAsync("", new Dictionary<string, object?>
        {
            [$"rooms/{code}/players/{player.Id}"] = player,
            [$"roomSecrets/{code}/playerKeys/{player.Id}"] = playerKey,
        }, ct);
        return JoinResult.Joined(code, player.Id, playerKey);
    }
}

public sealed record JoinResult(JoinStatus Status, string? Code = null, string? PlayerId = null, string? PlayerKey = null)
{
    public static JoinResult RoomNotFound { get; } = new(JoinStatus.RoomNotFound);
    public static JoinResult AlreadyStarted { get; } = new(JoinStatus.AlreadyStarted);
    public static JoinResult RoomFull { get; } = new(JoinStatus.RoomFull);

    public static JoinResult Joined(string code, string playerId, string playerKey) => new(JoinStatus.Joined, code, playerId, playerKey);
}

public enum StopWheelStatus
{
    Stopped,
    RoomNotFound,
    Forbidden,
    NotSpinning,
    TooLate,
}

public enum RestartStatus
{
    Restarted,
    RoomNotFound,
    Forbidden,
    NotFinished,
}

public enum EndStatus
{
    Ended,
    RoomNotFound,
    Forbidden,
    NotInProgress,
}

public enum AdvanceStatus
{
    Stale,
    Advanced,
    RoomNotFound,
    Forbidden,
    NotReady,
    InvalidState,
}

public enum AnswerStatus
{
    Stale,
    Eliminated,
    Forbidden,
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
    NoJeopardyQuestions,
    InvalidGameType,
    NoOpponents,
    NoBonusQuestions,
    InvalidMode,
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
