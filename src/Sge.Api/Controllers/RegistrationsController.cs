using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Application.Services;

namespace Sge.Api.Controllers;

[Authorize(Policy = "AlunoOrAbove")]
[Route("api/registrations")]
public sealed class RegistrationsController : ApiControllerBase
{
    private readonly InscricaoService _inscricaoService;

    public RegistrationsController(InscricaoService inscricaoService) => _inscricaoService = inscricaoService;

    [HttpPost]
    public async Task<ActionResult<ApiResponse<RegistrationDto>>> Register(
        [FromBody] CreateRegistrationRequestDto dto,
        CancellationToken ct)
    {
        var reg = await _inscricaoService.RegisterAsync(CurrentUserId, dto.EventId, ct);
        return CreatedEnvelope(reg, "Inscrição confirmada.");
    }

    [HttpGet("my")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RegistrationDto>>>> GetMyRegistrations(CancellationToken ct)
    {
        var list = await _inscricaoService.GetMyRegistrationsAsync(CurrentUserId, ct);
        return OkEnvelope(list);
    }

    [HttpGet("my/participations")]
    public async Task<ActionResult<ApiResponse<PaginatedResult<StudentParticipationDto>>>> GetMyParticipations(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var list = await _inscricaoService.GetMyParticipationsAsync(CurrentUserId, page, pageSize, ct);
        return OkEnvelope(list);
    }

    [HttpGet("{id:guid}/ticket")]
    public async Task<ActionResult<ApiResponse<TicketDetailsDto>>> GetTicket(Guid id, CancellationToken ct)
    {
        var ticket = await _inscricaoService.GetTicketAsync(id, CurrentUserId, CurrentUserRole, ct);
        return OkEnvelope(ticket);
    }

    [HttpPatch("{id:guid}/cancel")]
    public async Task<ActionResult<ApiResponse<RegistrationDto>>> Cancel(Guid id, CancellationToken ct)
    {
        var reg = await _inscricaoService.CancelAsync(id, CurrentUserId, CurrentUserRole, ct);
        return OkEnvelope(reg);
    }
}
