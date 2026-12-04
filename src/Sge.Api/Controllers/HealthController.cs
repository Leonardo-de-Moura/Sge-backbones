using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sge.Infrastructure.Persistence;

namespace Sge.Api.Controllers;

[ApiController]
public sealed class HealthController : ControllerBase
{
    private readonly SgeDbContext _db;

    public HealthController(SgeDbContext db) => _db = db;

    [AllowAnonymous]
    [HttpGet("/health")]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var canConnect = await _db.Database.CanConnectAsync(ct);
        if (!canConnect)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                status = "unhealthy",
                service = "sge-backbone",
                database = "unreachable"
            });
        }

        return Ok(new
        {
            status = "ok",
            service = "sge-backbone",
            database = "healthy"
        });
    }
}
