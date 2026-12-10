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
        var status = await rooms.StartAsync(code, request.HostKey, ct);

        return status switch
        {
            StartStatus.Started => NoContent(),
            StartStatus.RoomNotFound => NotFound(new { error = "Rummet finns inte." }),
            StartStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = "Du styr inte det här rummet." }),
            StartStatus.NoPlayers => Conflict(new { error = "Minst en spelare måste ha gått med." }),
            StartStatus.NoQuestions => Conflict(new { error = "Frågebanken är tom." }),
            _ => Conflict(new { error = "Spelet har redan startat." }),
        };
    }

    [HttpPost("{code}/advance")]
    public async Task<IActionResult> Advance(string code, StartRoomRequest request, CancellationToken ct)
    {
        var status = await rooms.AdvanceAsync(code, request.HostKey, ct);

        return status switch
        {
            AdvanceStatus.Advanced => NoContent(),
            AdvanceStatus.RoomNotFound => NotFound(new { error = "Rummet finns inte." }),
            AdvanceStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = "Du styr inte det här rummet." }),
            AdvanceStatus.NotReady => Conflict(new { error = "Frågan pågår fortfarande." }),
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

    [HttpPost("{code}/answer")]
    public async Task<IActionResult> Answer(string code, AnswerRequest request, CancellationToken ct)
    {
        var status = await rooms.AnswerAsync(code, request.PlayerId, request.OptionIndex, ct);

        return status switch
        {
            AnswerStatus.Accepted => NoContent(),
            AnswerStatus.RoomNotFound or AnswerStatus.PlayerNotFound =>
                NotFound(new { error = "Rummet eller spelaren finns inte." }),
            AnswerStatus.InvalidOption => BadRequest(new { error = "Ogiltigt svarsalternativ." }),
            AnswerStatus.AlreadyAnswered => Conflict(new { error = "Du har redan svarat." }),
            AnswerStatus.TooLate => Conflict(new { error = "Tiden är slut." }),
            _ => Conflict(new { error = "Ingen fråga pågår." }),
        };
    }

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
            JoinStatus.Joined => Ok(new JoinRoomResponse(result.Code!, result.PlayerId!)),
            JoinStatus.RoomNotFound => NotFound(new { error = "Rummet finns inte." }),
            JoinStatus.AlreadyStarted => Conflict(new { error = "Spelet har redan startat." }),
            _ => Conflict(new { error = "Rummet är fullt." }),
        };
    }
}
