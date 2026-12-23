using System.Security.Cryptography;
using System.Text;
using Quzzler.Api.Questions;

namespace Quzzler.Api.Rooms;

public sealed partial class RoomService
{
    private async Task<bool> HasPlayerKeyAsync(string code, string playerId, string? key, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(playerId)) return false;
        var stored = await database.GetAsync<string>($"roomSecrets/{code}/playerKeys/{playerId}", ct);
        return stored is not null && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(stored), Encoding.UTF8.GetBytes(key));
    }

    public Task<PlayerActionStatus> BetAsync(string code, BetRequest request, CancellationToken ct) =>
        InRoomAsync(code, normalized => BetCoreAsync(normalized, request, ct), ct);

    private async Task<PlayerActionStatus> BetCoreAsync(string code, BetRequest request, CancellationToken ct)
    {
        var room = await database.GetAsync<RoomRecord>($"rooms/{code}", ct);
        if (room is null) return PlayerActionStatus.RoomNotFound;
        if (room.State != nameof(RoomState.Betting) || room.Betting is not { } betting ||
            betting.StartedAt != request.BettingStartedAt) return PlayerActionStatus.InvalidState;
        if (!await HasPlayerKeyAsync(code, request.PlayerId, request.PlayerKey, ct)) return PlayerActionStatus.Forbidden;
        if (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() >= betting.EndsAt) return PlayerActionStatus.TooLate;
        var path = $"roomSecrets/{code}/bets/{request.PlayerId}";
        if (await database.GetAsync<int?>(path, ct) is not null) return PlayerActionStatus.AlreadySubmitted;
        var balance = await database.GetAsync<int?>($"rooms/{code}/scores/{request.PlayerId}", ct) ?? 0;
        if (request.Amount < 0 || request.Amount > balance) return PlayerActionStatus.InvalidAmount;
        await database.UpdateAsync("", new Dictionary<string, object?>
        {
            [path] = request.Amount,
            [$"rooms/{code}/betPlaced/{request.PlayerId}"] = true,
        }, ct);
        return PlayerActionStatus.Accepted;
    }

    public Task<PlayerActionStatus> ChooseBonusAsync(string code, BonusChoiceRequest request, CancellationToken ct) =>
        InRoomAsync(code, normalized => ChooseBonusCoreAsync(normalized, request, ct), ct);

    private async Task<PlayerActionStatus> ChooseBonusCoreAsync(string code, BonusChoiceRequest request, CancellationToken ct)
    {
        var room = await database.GetAsync<RoomRecord>($"rooms/{code}", ct);
        if (room is null) return PlayerActionStatus.RoomNotFound;
        if (room.State != nameof(RoomState.BonusOffer) || room.Bonus is not { } bonus ||
            bonus.StartedAt != request.OfferStartedAt) return PlayerActionStatus.InvalidState;
        if (request.PlayerId != bonus.WinnerId ||
            !await HasPlayerKeyAsync(code, request.PlayerId, request.PlayerKey, ct)) return PlayerActionStatus.Forbidden;
        if (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() >= bonus.EndsAt) return PlayerActionStatus.TooLate;
        if (!request.Accept)
        {
            await NextQuestionAsync(code, room, ct);
            return PlayerActionStatus.Accepted;
        }
        var index = room.CurrentQuestion?.Index ?? throw new InvalidOperationException("Bonus parent question is missing.");
        var question = await database.GetAsync<Question>($"roomSecrets/{code}/bonusQuestions/{index}", ct)
            ?? throw new InvalidOperationException("Reserved bonus question is missing.");
        var updates = QuestionUpdates(code, index, question);
        updates[$"rooms/{code}/state"] = nameof(RoomState.BonusPlaying);
        updates[$"rooms/{code}/bonus"] = bonus;
        await database.UpdateAsync("", updates, ct);
        return PlayerActionStatus.Accepted;
    }

    private static Dictionary<string, object?> PrepareQuestionUpdates(
        string code, int index, Question question, string roundType)
    {
        if (roundType != nameof(GameMode.Final))
        {
            var updates = QuestionUpdates(code, index, question);
            updates[$"rooms/{code}/betPlaced"] = null;
            updates[$"roomSecrets/{code}/bets"] = null;
            return updates;
        }
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return new()
        {
            [$"rooms/{code}/state"] = nameof(RoomState.Betting),
            [$"rooms/{code}/betting"] = new BettingRecord(index, question.Category, now, now + 15000),
            [$"rooms/{code}/currentQuestion"] = null,
            [$"rooms/{code}/introEndsAt"] = null,
            [$"rooms/{code}/reveal"] = null,
            [$"rooms/{code}/answered"] = null,
            [$"rooms/{code}/wheel"] = null,
            [$"rooms/{code}/bonus"] = null,
            [$"rooms/{code}/betPlaced"] = null,
            [$"roomSecrets/{code}/answers"] = null,
            [$"roomSecrets/{code}/correctIndex"] = null,
            [$"roomSecrets/{code}/bets"] = null,
        };
    }

    private async Task NextQuestionAsync(string code, RoomRecord room, CancellationToken ct)
    {
        if (room.EliminationWinners is not null)
        {
            await database.UpdateAsync("", FinishedUpdates(code), ct);
            return;
        }
        var next = (room.CurrentQuestion?.Index
            ?? throw new InvalidOperationException("Previous question is missing.")) + 1;
        if (room.Rounds is { } rounds && room.RoundIndex + 1 < rounds.Length &&
            next == rounds[room.RoundIndex + 1].FirstQuestionIndex)
        {
            await database.UpdateAsync("", IntroUpdates(code, rounds[room.RoundIndex + 1]), ct);
            return;
        }
        var question = await database.GetAsync<Question>($"roomSecrets/{code}/questions/{next}", ct);
        if (question is null && room.Lives is not null && room.SuddenDeath)
        {
            var used = await database.GetAsync<Question[]>($"roomSecrets/{code}/questions", ct) ?? [];
            question = (await questionBank.PickRandomAsync(1, ct, "Choice", used.Select(q => q.Text).ToHashSet())).FirstOrDefault();
            if (question is not null)
            {
                var extra = QuestionUpdates(code, next, question);
                extra[$"roomSecrets/{code}/questions/{next}"] = question;
                extra[$"rooms/{code}/questionCount"] = next + 1;
                var extended = room.Rounds!.ToArray();
                extended[room.RoundIndex] = extended[room.RoundIndex] with
                {
                    QuestionCount = extended[room.RoundIndex].QuestionCount + 1,
                };
                extra[$"rooms/{code}/rounds"] = extended;
                await database.UpdateAsync("", extra, ct);
                return;
            }
            var winners = room.Lives.Where(player => player.Value > 0).Select(player => player.Key).ToArray();
            var scores = await database.GetAsync<Dictionary<string, int>>($"rooms/{code}/scores", ct) ?? [];
            foreach (var id in winners) scores[id] = scores.GetValueOrDefault(id) + 1000;
            var finish = FinishedUpdates(code);
            finish[$"rooms/{code}/eliminationWinners"] = winners;
            finish[$"rooms/{code}/scores"] = scores;
            await database.UpdateAsync("", finish, ct);
            return;
        }
        if (question is not null)
        {
            await database.UpdateAsync("", PrepareQuestionUpdates(code, next, question,
                room.Rounds?[room.RoundIndex].Type ?? nameof(GameMode.Standard)), ct);
            return;
        }
        await database.UpdateAsync("", FinishedUpdates(code), ct);
    }

    private static Dictionary<string, object?> FinishedUpdates(string code) => new()
        {
            [$"rooms/{code}/state"] = nameof(RoomState.Finished),
            [$"rooms/{code}/currentQuestion"] = null,
            [$"rooms/{code}/reveal"] = null,
            [$"rooms/{code}/answered"] = null,
            [$"rooms/{code}/wheel"] = null,
            [$"rooms/{code}/bonus"] = null,
            [$"rooms/{code}/betting"] = null,
            [$"rooms/{code}/betPlaced"] = null,
            [$"roomSecrets/{code}/answers"] = null,
            [$"roomSecrets/{code}/bets"] = null,
            [$"roomSecrets/{code}/correctAnswer"] = null,
            [$"roomSecrets/{code}/acceptedAnswers"] = null,
        };
}

public enum PlayerActionStatus
{
    Accepted,
    RoomNotFound,
    Forbidden,
    InvalidState,
    TooLate,
    AlreadySubmitted,
    InvalidAmount,
}
