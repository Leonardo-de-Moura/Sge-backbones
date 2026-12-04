using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Sge.Application.Common;
using Sge.Domain.Common;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;

namespace Sge.Api.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected Guid CurrentUserId
    {
        get
        {
            var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
            if (!Guid.TryParse(raw, out var id))
                throw new UnauthorizedException();
            return id;
        }
    }

    protected PapelUsuario CurrentUserRole
    {
        get
        {
            var raw = User.FindFirstValue(ClaimTypes.Role) ?? User.FindFirstValue("role");
            if (!DomainMappings.TryParsePapel(raw, out var role))
                throw new UnauthorizedException();
            return role;
        }
    }

    protected RequestMetadata CurrentMetadata => new()
    {
        IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
        UserAgent = Request.Headers.UserAgent.ToString(),
        CorrelationId = HttpContext.TraceIdentifier
    };

    protected ActionResult<ApiResponse<T>> OkEnvelope<T>(T data, string? message = null)
        => Ok(ApiResponse<T>.Ok(data, message));

    protected ActionResult<ApiResponse<T>> CreatedEnvelope<T>(T data, string? message = null)
        => StatusCode(StatusCodes.Status201Created, ApiResponse<T>.Ok(data, message));
}
