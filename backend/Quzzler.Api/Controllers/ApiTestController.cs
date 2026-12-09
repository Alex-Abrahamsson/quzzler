using Microsoft.AspNetCore.Mvc;
using Quzzler.Api.Contracts;

namespace Quzzler.Api.Controllers;

[ApiController]
[Route("api/test")]
public sealed class ApiTestController : ControllerBase
{
    [HttpGet]
    public ActionResult<ApiTestResponse> Get()
    {
        return Ok(new ApiTestResponse(
            "Anropet till Quzzler API lyckades.",
            DateTimeOffset.UtcNow));
    }
}
