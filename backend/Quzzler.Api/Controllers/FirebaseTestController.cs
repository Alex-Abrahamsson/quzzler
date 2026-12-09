using Microsoft.AspNetCore.Mvc;
using Quzzler.Api.Firebase;

namespace Quzzler.Api.Controllers;

[ApiController]
[Route("api/firebase-test")]
public sealed class FirebaseTestController(RealtimeDatabaseClient database) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var written = DateTimeOffset.UtcNow.ToString("O");
        await database.SetAsync("diagnostics/lastPing", written, ct);
        var read = await database.GetAsync<string>("diagnostics/lastPing", ct);

        return Ok(new { written, read, matches = written == read });
    }
}
