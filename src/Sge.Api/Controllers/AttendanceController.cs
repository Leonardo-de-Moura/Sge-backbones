using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Application.Services;

namespace Sge.Api.Controllers;

[Route("api/attendance")]
public sealed class AttendanceController : ApiControllerBase
{
    private readonly PresencaService _presencaService;

    public AttendanceController(PresencaService presencaService) => _presencaService = presencaService;

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpGet("event/{eventId:guid}")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ParticipantAttendanceDto>>>> GetByEvent(
        Guid eventId,
        CancellationToken ct)
    {
        var list = await _presencaService.GetEventAttendanceAsync(eventId, CurrentUserId, CurrentUserRole, ct);
        return OkEnvelope(list);
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<ApiResponse<ParticipantAttendanceDto>>> UpdateSingle(
        Guid id,
        [FromBody] UpdateAttendanceRequestDto dto,
        CancellationToken ct)
    {
        var item = await _presencaService.UpdateAttendanceAsync(id, CurrentUserId, CurrentUserRole, dto.Status, ct);
        return OkEnvelope(item);
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpPost("bulk")]
    public async Task<ActionResult<ApiResponse<object?>>> BulkUpdate(
        [FromBody] BulkAttendanceRequestDto dto,
        CancellationToken ct)
    {
        await _presencaService.BulkUpdateAttendanceAsync(dto, CurrentUserId, CurrentUserRole, ct);
        return OkEnvelope<object?>(null, "Presenças atualizadas.");
    }

    [Authorize(Policy = "AlunoOrAbove")]
    [HttpPost("check-in")]
    public async Task<ActionResult<ApiResponse<CheckInResultDto>>> CheckIn(
        [FromBody] QrCheckInRequestDto dto,
        CancellationToken ct)
    {
        var result = await _presencaService.CheckInWithQrCodeAsync(CurrentUserId, dto, ct);
        return OkEnvelope(result);
    }
}
