using Microsoft.AspNetCore.Mvc;
using Quzzler.Api.Rooms;

namespace Quzzler.Api.Controllers;

[ApiController]
[Route("api/rooms")]
public sealed class RoomsController(RoomService rooms) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<CreateRoomResponse>> Create(CancellationToken ct)
    {
        var (code, hostKey) = await rooms.CreateAsync(ct);
        return Ok(new CreateRoomResponse(code, hostKey));
    }

    [HttpPost("{code}/start")]
    public async Task<IActionResult> Start(string code, StartRoomRequest request, CancellationToken ct)
    {
        var status = await rooms.StartAsync(code, request.HostKey, request.Mode, request.GameType, ct);

        return status switch
        {
            StartStatus.Started => NoContent(),
            StartStatus.InvalidMode => BadRequest(new { error = "Ogiltig spelform." }),
            StartStatus.InvalidGameType => BadRequest(new { error = "Ogiltigt spelläge." }),
            StartStatus.RoomNotFound => NotFound(new { error = "Rummet finns inte." }),
            StartStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = "Du styr inte det här rummet." }),
            StartStatus.NoPlayers => Conflict(new { error = "Minst en spelare måste ha gått med." }),
            StartStatus.NoOpponents => Conflict(new { error = "Utslagning behöver minst två spelare." }),
            StartStatus.NoQuestions => Conflict(new { error = "Det finns inga giltiga frågor för vald spelform." }),
            StartStatus.NoBonusQuestions => Conflict(new { error = "Frågebanken behöver fler frågor för bonusrundan." }),
            StartStatus.NoJeopardyQuestions => Conflict(new { error = "Jeopardy behöver minst sex kategorier med fem frågor vardera." }),
            _ => Conflict(new { error = "Spelet har redan startat." }),
        };
    }

    [HttpPost("{code}/jeopardy/select")]
    public async Task<IActionResult> SelectJeopardyCell(
        string code, SelectJeopardyCellRequest request, CancellationToken ct) =>
        JeopardyActionResponse(await rooms.SelectJeopardyCellAsync(code, request, ct));

    [HttpPost("{code}/jeopardy/buzz")]
    public async Task<IActionResult> BuzzJeopardy(
        string code, JeopardyBuzzRequest request, CancellationToken ct) =>
        JeopardyActionResponse(await rooms.BuzzJeopardyAsync(code, request, ct));

    [HttpPost("{code}/advance")]
    public async Task<IActionResult> Advance(string code, AdvanceRoomRequest request, CancellationToken ct)
    {
        var status = await rooms.AdvanceAsync(code, request.HostKey, request.ExpectedState, request.ExpectedVersion, ct);

        return status switch
        {
            AdvanceStatus.Advanced => NoContent(),
            AdvanceStatus.RoomNotFound => NotFound(new { error = "Rummet finns inte." }),
            AdvanceStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = "Du styr inte det här rummet." }),
            AdvanceStatus.NotReady => Conflict(new { error = "Frågan pågår fortfarande." }),
            AdvanceStatus.Stale => Conflict(new { error = "Spelet har redan gått vidare." }),
            _ => Conflict(new { error = "Går inte att gå vidare just nu." }),
        };
    }

    [HttpPost("{code}/restart")]
    public async Task<IActionResult> Restart(string code, StartRoomRequest request, CancellationToken ct)
    {
        var status = await rooms.RestartAsync(code, request.HostKey, ct);

        return status switch
        {
            RestartStatus.Restarted => NoContent(),
            RestartStatus.RoomNotFound => NotFound(new { error = "Rummet finns inte." }),
            RestartStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = "Du styr inte det här rummet." }),
            _ => Conflict(new { error = "Spelet är inte slut än." }),
        };
    }

    [HttpPost("{code}/end")]
    public async Task<IActionResult> End(string code, EndRoomRequest request, CancellationToken ct)
    {
        var status = await rooms.EndAsync(code, request.HostKey, ct);

        return status switch
        {
            EndStatus.Ended => NoContent(),
            EndStatus.RoomNotFound => NotFound(new { error = "Rummet finns inte." }),
            EndStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden,
                new { error = "Du styr inte det här rummet." }),
            _ => Conflict(new { error = "Spelet är inte igång." }),
        };
    }

    [HttpPost("{code}/wheel/stop")]
    public async Task<IActionResult> StopWheel(string code, StopWheelRequest request, CancellationToken ct)
    {
        var status = await rooms.StopWheelAsync(code, request.PlayerId, request.PlayerKey, request.WheelStartedAt, ct);
        return status switch
        {
            StopWheelStatus.Stopped => NoContent(),
            StopWheelStatus.RoomNotFound => NotFound(new { error = "Rummet finns inte." }),
            StopWheelStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden,
                new { error = "Bara vinnaren kan stoppa hjulet från sin mobil." }),
            StopWheelStatus.TooLate => Conflict(new { error = "Tiden är slut. Hjulet stoppas automatiskt." }),
            _ => Conflict(new { error = "Hjulet snurrar inte längre." }),
        };
    }

    [HttpPost("{code}/answer")]
    public async Task<IActionResult> Answer(string code, AnswerRequest request, CancellationToken ct)
    {
        var status = await rooms.AnswerAsync(code, request, ct);

        return status switch
        {
            AnswerStatus.Accepted => NoContent(),
            AnswerStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden,
                new { error = "Du får inte besvara den här frågan från denna mobil." }),
            AnswerStatus.Stale => Conflict(new { error = "Det svaret gäller en tidigare fråga." }),
            AnswerStatus.Eliminated => Conflict(new { error = "Du är utslagen ur rundan." }),
            AnswerStatus.RoomNotFound or AnswerStatus.PlayerNotFound =>
                NotFound(new { error = "Rummet eller spelaren finns inte." }),
            AnswerStatus.InvalidOption => BadRequest(new { error = "Ogiltigt svar för denna frågetyp." }),
            AnswerStatus.AlreadyAnswered => Conflict(new { error = "Du har redan svarat." }),
            AnswerStatus.TooLate => Conflict(new { error = "Tiden är slut." }),
            _ => Conflict(new { error = "Ingen fråga pågår." }),
        };
    }

    [HttpPost("{code}/bet")]
    public async Task<IActionResult> Bet(string code, BetRequest request, CancellationToken ct) =>
        PlayerActionResponse(await rooms.BetAsync(code, request, ct));

    [HttpPost("{code}/bonus/choice")]
    public async Task<IActionResult> ChooseBonus(string code, BonusChoiceRequest request, CancellationToken ct) =>
        PlayerActionResponse(await rooms.ChooseBonusAsync(code, request, ct));

    private IActionResult PlayerActionResponse(PlayerActionStatus status) => status switch
    {
        PlayerActionStatus.Accepted => NoContent(),
        PlayerActionStatus.RoomNotFound => NotFound(new { error = "Rummet finns inte." }),
        PlayerActionStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden,
            new { error = "Du får inte göra detta val från denna mobil." }),
        PlayerActionStatus.InvalidAmount => BadRequest(new { error = "Satsa mellan 0 och dina tillgängliga poäng." }),
        PlayerActionStatus.AlreadySubmitted => Conflict(new { error = "Ditt val är redan skickat." }),
        PlayerActionStatus.TooLate => Conflict(new { error = "Tiden för valet är slut." }),
        _ => Conflict(new { error = "Det går inte att göra valet just nu." }),
    };

    private IActionResult JeopardyActionResponse(JeopardyActionStatus status) => status switch
    {
        JeopardyActionStatus.Accepted => NoContent(),
        JeopardyActionStatus.RoomNotFound => NotFound(new { error = "Rummet finns inte." }),
        JeopardyActionStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden,
            new { error = "Du får inte göra detta val." }),
        JeopardyActionStatus.InvalidCell => BadRequest(new { error = "Ogiltig Jeopardy-ruta." }),
        JeopardyActionStatus.Stale => Conflict(new { error = "Spelplanen har redan ändrats." }),
        JeopardyActionStatus.AlreadyUsed => Conflict(new { error = "Den rutan är redan använd." }),
        JeopardyActionStatus.AlreadyActed => Conflict(new { error = "Du har redan buzzat på den här frågan." }),
        JeopardyActionStatus.TooLate => Conflict(new { error = "Buzzertiden är slut." }),
        _ => Conflict(new { error = "Jeopardy-spelet är inte i rätt läge." }),
    };

    [HttpPost("{code}/join")]
    public async Task<ActionResult<JoinRoomResponse>> Join(string code, JoinRoomRequest request, CancellationToken ct)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 20)
        {
            return BadRequest(new { error = "Namnet måste vara 1–20 tecken." });
        }

        var result = await rooms.JoinAsync(code, name, ct);

        return result.Status switch
        {
            JoinStatus.Joined => Ok(new JoinRoomResponse(result.Code!, result.PlayerId!, result.PlayerKey!)),
            JoinStatus.RoomNotFound => NotFound(new { error = "Rummet finns inte." }),
            JoinStatus.AlreadyStarted => Conflict(new { error = "Spelet har redan startat." }),
            _ => Conflict(new { error = "Rummet är fullt." }),
        };
    }
}
