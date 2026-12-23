using Quzzler.Api.Questions;

namespace Quzzler.Api.Rooms;

public sealed partial class RoomService
{
    public Task<JeopardyActionStatus> SelectJeopardyCellAsync(
        string code, SelectJeopardyCellRequest request, CancellationToken ct) =>
        InRoomAsync(code, normalized => SelectJeopardyCellCoreAsync(normalized, request, ct), ct);

    private async Task<JeopardyActionStatus> SelectJeopardyCellCoreAsync(
        string code, SelectJeopardyCellRequest request, CancellationToken ct)
    {
        var room = await database.GetAsync<RoomRecord>($"rooms/{code}", ct);
        if (room is null) return JeopardyActionStatus.RoomNotFound;
        if (room.State != nameof(RoomState.JeopardyBoard) || room.GameType != "Jeopardy" ||
            room.Jeopardy is not { } board)
            return JeopardyActionStatus.InvalidState;
        if (board.BoardStartedAt != request.BoardStartedAt) return JeopardyActionStatus.Stale;
        if (request.CellIndex is < 0 or >= JeopardyRules.CellCount ||
            board.UsedCells.Length != JeopardyRules.CellCount)
            return JeopardyActionStatus.InvalidCell;
        if (request.PlayerId != board.ChooserId ||
            !await HasPlayerKeyAsync(code, request.PlayerId, request.PlayerKey, ct))
            return JeopardyActionStatus.Forbidden;

        if (board.UsedCells[request.CellIndex]) return JeopardyActionStatus.AlreadyUsed;
        if (await database.GetAsync<PlayerRecord>($"rooms/{code}/players/{request.PlayerId}", ct) is null)
            return JeopardyActionStatus.Forbidden;

        var question = await database.GetAsync<Question>(
            $"roomSecrets/{code}/jeopardyQuestions/{request.CellIndex}", ct);
        if (question is null) throw new InvalidOperationException("Jeopardy board question is missing.");

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var endsAt = now + JeopardyRules.ReadingSeconds * 1000L;
        await database.UpdateAsync("", new Dictionary<string, object?>
        {
            [$"rooms/{code}/state"] = nameof(RoomState.JeopardyReading),
            [$"rooms/{code}/currentQuestion"] = new QuestionRecord(
                request.CellIndex, question.Text, question.Options, now, endsAt, question.Kind),
            [$"rooms/{code}/jeopardy"] = board with
            {
                SelectedCell = request.CellIndex,
                AnswererId = null,
                BuzzedIds = null,
                PhaseEndsAt = endsAt,
                LastAnswererId = null,
                LastAnswerCorrect = null,
                LastAnswerTimedOut = null,
            },
            [$"rooms/{code}/answered"] = null,
            [$"rooms/{code}/reveal"] = null,
            [$"roomSecrets/{code}/answers"] = null,
            [$"roomSecrets/{code}/correctIndex"] = question.Kind == "Text" ? null : question.CorrectIndex,
            [$"roomSecrets/{code}/correctAnswer"] = question.CorrectAnswer,
            [$"roomSecrets/{code}/acceptedAnswers"] = question.AcceptedAnswers,
        }, ct);
        return JeopardyActionStatus.Accepted;
    }

    public Task<JeopardyActionStatus> BuzzJeopardyAsync(
        string code, JeopardyBuzzRequest request, CancellationToken ct) =>
        InRoomAsync(code, normalized => BuzzJeopardyCoreAsync(normalized, request, ct), ct);

    private async Task<JeopardyActionStatus> BuzzJeopardyCoreAsync(
        string code, JeopardyBuzzRequest request, CancellationToken ct)
    {
        var room = await database.GetAsync<RoomRecord>($"rooms/{code}", ct);
        if (room is null) return JeopardyActionStatus.RoomNotFound;
        if (room.State != nameof(RoomState.JeopardyBuzz) ||
            room.CurrentQuestion is not { } question ||
            room.Jeopardy is not { SelectedCell: not null } board)
            return JeopardyActionStatus.InvalidState;
        if (question.StartedAt != request.QuestionStartedAt) return JeopardyActionStatus.Stale;
        if (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() >= question.EndsAt)
            return JeopardyActionStatus.TooLate;
        if (await database.GetAsync<PlayerRecord>($"rooms/{code}/players/{request.PlayerId}", ct) is null ||
            !await HasPlayerKeyAsync(code, request.PlayerId, request.PlayerKey, ct))
            return JeopardyActionStatus.Forbidden;
        if (board.BuzzedIds?.Contains(request.PlayerId, StringComparer.Ordinal) == true)
            return JeopardyActionStatus.AlreadyActed;

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var endsAt = now + JeopardyRules.AnswerSeconds * 1000L;
        await database.UpdateAsync("", new Dictionary<string, object?>
        {
            [$"rooms/{code}/state"] = nameof(RoomState.JeopardyAnswer),
            [$"rooms/{code}/currentQuestion/endsAt"] = endsAt,
            [$"rooms/{code}/jeopardy"] = board with
            {
                AnswererId = request.PlayerId,
                BuzzedIds = [.. (board.BuzzedIds ?? []), request.PlayerId],
                PhaseEndsAt = endsAt,
            },
        }, ct);
        return JeopardyActionStatus.Accepted;
    }

    private async Task<AnswerStatus> AnswerJeopardyAsync(
        string code, RoomRecord room, QuestionRecord question, string playerId,
        AnswerRequest request, long now, CancellationToken ct)
    {
        var board = room.Jeopardy
            ?? throw new InvalidOperationException("Jeopardy board is missing.");
        var cell = board.SelectedCell
            ?? throw new InvalidOperationException("Jeopardy cell is missing.");
        var value = JeopardyRules.CellValue(cell);
        int? correctIndex = question.Kind == "Text"
            ? null
            : await database.GetAsync<int?>($"roomSecrets/{code}/correctIndex", ct)
                ?? throw new InvalidOperationException("Jeopardy answer is missing.");
        var correctAnswer = question.Kind == "Text"
            ? await database.GetAsync<string>($"roomSecrets/{code}/correctAnswer", ct)
                ?? throw new InvalidOperationException("Jeopardy text answer is missing.")
            : null;
        var acceptedAnswers = question.Kind == "Text"
            ? await database.GetAsync<string[]>($"roomSecrets/{code}/acceptedAnswers", ct) ?? []
            : [];
        var isCorrect = question.Kind == "Text"
            ? JeopardyAnswerRules.IsCorrect(
                request.AnswerText,
                correctAnswer ?? throw new InvalidOperationException("Jeopardy text answer is missing."),
                acceptedAnswers)
            : request.OptionIndex == correctIndex;
        var answerPath = $"roomSecrets/{code}/answers/{playerId}";
        if (await database.GetAsync<AnswerRecord>(answerPath, ct) is not null)
            return AnswerStatus.AlreadyAnswered;

        var answers = await database.GetAsync<Dictionary<string, AnswerRecord>>(
            $"roomSecrets/{code}/answers", ct) ?? [];
        var scores = await database.GetAsync<Dictionary<string, int>>($"rooms/{code}/scores", ct) ?? [];
        var players = await database.GetAsync<Dictionary<string, PlayerRecord>>($"rooms/{code}/players", ct) ?? [];
        var gained = scores.Keys.ToDictionary(id => id, _ => 0);
        var correct = scores.Keys.ToDictionary(id => id, _ => false);
        var counts = new int[question.Options?.Length ?? 0];
        foreach (var (id, answer) in answers)
        {
            if (answer.OptionIndex >= 0 && answer.OptionIndex < counts.Length)
                counts[answer.OptionIndex]++;
            gained[id] = answer.Points;
        }
        if (request.OptionIndex >= 0 && request.OptionIndex < counts.Length)
            counts[request.OptionIndex]++;
        var points = isCorrect ? value : -value;
        answers[playerId] = new AnswerRecord(
            request.OptionIndex, now, isCorrect, points, AnswerText: request.AnswerText);
        gained[playerId] = points;
        correct[playerId] = isCorrect;
        scores[playerId] = JeopardyRules.AddScore(scores.GetValueOrDefault(playerId), points);
        var usedCells = board.UsedCells.ToArray();
        usedCells[cell] = true;

        var remaining = players.Keys.Any(id => board.BuzzedIds?.Contains(id, StringComparer.Ordinal) != true);
        var updates = new Dictionary<string, object?>
        {
            [$"rooms/{code}/scores"] = scores,
            [$"rooms/{code}/answered/{playerId}"] = true,
        };

        if (isCorrect)
        {
            var nextBoard = board with
            {
                UsedCells = usedCells,
                ChooserId = playerId,
                BoardStartedAt = now,
                SelectedCell = null,
                AnswererId = null,
                BuzzedIds = null,
                PhaseEndsAt = null,
                LastAnswererId = playerId,
                LastAnswerCorrect = true,
                LastAnswerTimedOut = false,
            };
            if (usedCells.All(used => used))
            {
                updates[$"rooms/{code}/state"] = nameof(RoomState.Finished);
            }
            else
            {
                updates[$"rooms/{code}/state"] = nameof(RoomState.JeopardyBoard);
            }
            updates[$"rooms/{code}/currentQuestion"] = null;
            updates[$"rooms/{code}/reveal"] = null;
            updates[$"rooms/{code}/jeopardy"] = nextBoard;
            updates[$"roomSecrets/{code}/answers"] = null;
            updates[$"roomSecrets/{code}/correctIndex"] = null;
            updates[$"roomSecrets/{code}/correctAnswer"] = null;
            updates[$"roomSecrets/{code}/acceptedAnswers"] = null;
        }
        else if (!remaining)
        {
            updates[answerPath] = answers[playerId];
            var correctAnswerIndex = correctIndex ?? -1;
            AddJeopardyReveal(code, updates, question, board with
            {
                UsedCells = usedCells,
                AnswererId = null,
                LastAnswererId = playerId,
                LastAnswerCorrect = false,
                LastAnswerTimedOut = false,
            }, gained, correct, counts, correctAnswerIndex, now, correctAnswer);
        }
        else
        {
            updates[answerPath] = answers[playerId];
            var endsAt = now + JeopardyRules.BuzzSeconds * 1000L;
            updates[$"rooms/{code}/state"] = nameof(RoomState.JeopardyBuzz);
            updates[$"rooms/{code}/currentQuestion/endsAt"] = endsAt;
            updates[$"rooms/{code}/jeopardy"] = board with
            {
                AnswererId = null,
                PhaseEndsAt = endsAt,
                LastAnswererId = playerId,
                LastAnswerCorrect = false,
                LastAnswerTimedOut = false,
            };
        }

        await database.UpdateAsync("", updates, ct);
        return AnswerStatus.Accepted;
    }

    private static void AddJeopardyReveal(
        string code, Dictionary<string, object?> updates, QuestionRecord question,
        JeopardyRecord board,
        Dictionary<string, int> gained, Dictionary<string, bool> correct, int[] counts,
        int correctIndex, long now, string? correctAnswer = null)
    {
        var cell = board.SelectedCell
            ?? throw new InvalidOperationException("Jeopardy cell is missing.");
        var usedCells = board.UsedCells.ToArray();
        usedCells[cell] = true;
        var endsAt = now + JeopardyRules.RevealSeconds * 1000L;
        updates[$"rooms/{code}/state"] = nameof(RoomState.JeopardyReveal);
        updates[$"rooms/{code}/currentQuestion/endsAt"] = endsAt;
        updates[$"rooms/{code}/jeopardy"] = board with
        {
            UsedCells = usedCells,
            AnswererId = null,
            PhaseEndsAt = endsAt,
        };
        updates[$"rooms/{code}/reveal"] = new RevealRecord(
            correctIndex, counts, gained, correct, CorrectAnswer: correctAnswer);
    }

    private async Task<AdvanceStatus> AdvanceJeopardyAsync(
        string code, RoomRecord room, long now, CancellationToken ct)
    {
        if (room.CurrentQuestion is not { } question || room.Jeopardy is not { } board)
            return AdvanceStatus.InvalidState;
        if (room.State == nameof(RoomState.JeopardyReading))
        {
            if (now < question.EndsAt) return AdvanceStatus.NotReady;
            var endsAt = now + JeopardyRules.BuzzSeconds * 1000L;
            await database.UpdateAsync("", new Dictionary<string, object?>
            {
                [$"rooms/{code}/state"] = nameof(RoomState.JeopardyBuzz),
                [$"rooms/{code}/currentQuestion/endsAt"] = endsAt,
                [$"rooms/{code}/jeopardy/phaseEndsAt"] = endsAt,
            }, ct);
            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.JeopardyBuzz))
        {
            if (now < question.EndsAt) return AdvanceStatus.NotReady;
            await RevealJeopardyAsync(code, room, question, board, now, ct);
            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.JeopardyAnswer))
        {
            if (now < question.EndsAt) return AdvanceStatus.NotReady;
            var players = await database.GetAsync<Dictionary<string, PlayerRecord>>($"rooms/{code}/players", ct) ?? [];
            var answerer = board.AnswererId
                ?? throw new InvalidOperationException("Jeopardy answerer is missing.");
            var timedOutBoard = board with
            {
                AnswererId = null,
                LastAnswererId = answerer,
                LastAnswerCorrect = null,
                LastAnswerTimedOut = true,
            };
            if (JeopardyRules.AllPlayersBuzzed(players.Keys, timedOutBoard.BuzzedIds ?? []))
            {
                await RevealJeopardyAsync(code, room, question, timedOutBoard, now, ct);
            }
            else
            {
                var endsAt = now + JeopardyRules.BuzzSeconds * 1000L;
                await database.UpdateAsync("", new Dictionary<string, object?>
                {
                    [$"rooms/{code}/state"] = nameof(RoomState.JeopardyBuzz),
                    [$"rooms/{code}/currentQuestion/endsAt"] = endsAt,
                    [$"rooms/{code}/jeopardy"] = timedOutBoard with { PhaseEndsAt = endsAt },
                }, ct);
            }
            return AdvanceStatus.Advanced;
        }

        if (room.State == nameof(RoomState.JeopardyReveal))
        {
            if (now < question.EndsAt) return AdvanceStatus.NotReady;
            var nextBoard = board with
            {
                BoardStartedAt = now,
                SelectedCell = null,
                AnswererId = null,
                BuzzedIds = null,
                PhaseEndsAt = null,
            };
            if (nextBoard.UsedCells.All(used => used))
            {
                var updates = FinishedUpdates(code);
                updates[$"rooms/{code}/jeopardy"] = nextBoard;
                await database.UpdateAsync("", updates, ct);
            }
            else
            {
                await ReturnToJeopardyBoardAsync(code, nextBoard, ct);
            }
            return AdvanceStatus.Advanced;
        }

        return AdvanceStatus.InvalidState;
    }

    private async Task RevealJeopardyAsync(
        string code, RoomRecord room, QuestionRecord question, JeopardyRecord board, long now,
        CancellationToken ct)
    {
        var answers = await database.GetAsync<Dictionary<string, AnswerRecord>>(
            $"roomSecrets/{code}/answers", ct) ?? [];
        var scores = await database.GetAsync<Dictionary<string, int>>($"rooms/{code}/scores", ct) ?? [];
        var correctIndex = question.Kind == "Text"
            ? -1
            : await database.GetAsync<int?>($"roomSecrets/{code}/correctIndex", ct)
                ?? throw new InvalidOperationException("Jeopardy answer is missing.");
        var correctAnswer = question.Kind == "Text"
            ? await database.GetAsync<string>($"roomSecrets/{code}/correctAnswer", ct)
                ?? throw new InvalidOperationException("Jeopardy text answer is missing.")
            : null;
        var counts = new int[question.Options?.Length ?? 0];
        var gained = scores.Keys.ToDictionary(id => id, _ => 0);
        var correct = scores.Keys.ToDictionary(id => id, _ => false);
        foreach (var (id, answer) in answers)
        {
            if (answer.OptionIndex >= 0 && answer.OptionIndex < counts.Length)
                counts[answer.OptionIndex]++;
            gained[id] = answer.Points;
            correct[id] = answer.IsCorrect;
        }

        var updates = new Dictionary<string, object?>();
        AddJeopardyReveal(code, updates, question, board,
            gained, correct, counts, correctIndex, now, correctAnswer);
        await database.UpdateAsync("", updates, ct);
    }

    private Task ReturnToJeopardyBoardAsync(
        string code, JeopardyRecord board, CancellationToken ct) =>
        database.UpdateAsync("", new Dictionary<string, object?>
        {
            [$"rooms/{code}/state"] = nameof(RoomState.JeopardyBoard),
            [$"rooms/{code}/jeopardy"] = board,
            [$"rooms/{code}/currentQuestion"] = null,
            [$"rooms/{code}/answered"] = null,
            [$"rooms/{code}/reveal"] = null,
            [$"roomSecrets/{code}/answers"] = null,
            [$"roomSecrets/{code}/correctIndex"] = null,
            [$"roomSecrets/{code}/correctAnswer"] = null,
            [$"roomSecrets/{code}/acceptedAnswers"] = null,
        }, ct);
}

public enum JeopardyActionStatus
{
    Accepted,
    RoomNotFound,
    Forbidden,
    InvalidState,
    InvalidCell,
    Stale,
    AlreadyUsed,
    AlreadyActed,
    TooLate,
}
