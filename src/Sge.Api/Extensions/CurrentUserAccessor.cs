using System.Security.Claims;
using Sge.Application.Abstractions;
using Sge.Application.Common;
using Sge.Domain.Common;
using Sge.Domain.Enums;

namespace Sge.Api.Extensions;

public sealed class CurrentUserAccessor : ICurrentUserAccessor
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserAccessor(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? UserId
    {
        get
        {
            var raw = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? _httpContextAccessor.HttpContext?.User.FindFirstValue("sub");
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }

    public string? Email =>
        _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Email)
        ?? _httpContextAccessor.HttpContext?.User.FindFirstValue("email");

    public PapelUsuario? Role
    {
        get
        {
            var raw = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Role)
                      ?? _httpContextAccessor.HttpContext?.User.FindFirstValue("role");
            return DomainMappings.TryParsePapel(raw, out var papel) ? papel : null;
        }
    }

    public bool IsAuthenticated => _httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated == true;

    public RequestMetadata GetMetadata()
    {
        var ctx = _httpContextAccessor.HttpContext;
        return new RequestMetadata
        {
            IpAddress = ctx?.Connection.RemoteIpAddress?.ToString(),
            UserAgent = ctx?.Request.Headers.UserAgent.ToString(),
            CorrelationId = ctx?.TraceIdentifier
        };
    }
}
