using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Application.Services;

namespace Sge.Api.Controllers;

[Authorize(Policy = "AdminOnly")]
[Route("api/admin")]
public sealed class AdminController : ApiControllerBase
{
    private readonly AdminService _adminService;
    private readonly EventoService _eventoService;

    public AdminController(AdminService adminService, EventoService eventoService)
    {
        _adminService = adminService;
        _eventoService = eventoService;
    }

    [HttpGet("metricas")]
    public async Task<ActionResult<ApiResponse<AdminMetricsDto>>> GetMetrics(CancellationToken ct)
    {
        var metrics = await _adminService.GetMetricsAsync(ct);
        return OkEnvelope(metrics);
    }

    [HttpGet("auditoria/vagas")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<EventCapacityDiscrepancyDto>>>> GetCapacityDiscrepancies(
        CancellationToken ct)
    {
        var discrepancies = await _adminService.GetCapacityDiscrepanciesAsync(ct);
        return OkEnvelope(discrepancies);
    }

    [HttpGet("usuarios")]
    public async Task<ActionResult<ApiResponse<PaginatedResult<AdminUserSummaryDto>>>> GetUsers(
        [FromQuery] AdminUsersFilterQuery filter,
        CancellationToken ct)
    {
        var result = await _adminService.GetUsersAsync(filter, ct);
        return OkEnvelope(result);
    }

    [HttpGet("usuarios/{id:guid}")]
    public async Task<ActionResult<ApiResponse<AdminUserSummaryDto>>> GetUserById(Guid id, CancellationToken ct)
    {
        var user = await _adminService.GetUserByIdAsync(id, ct);
        return OkEnvelope(user);
    }

    [HttpPatch("usuarios/{id:guid}/papel")]
    public async Task<ActionResult<ApiResponse<AdminUserSummaryDto>>> UpdateUserRole(
        Guid id,
        [FromBody] UpdateUserRoleRequestDto dto,
        CancellationToken ct)
    {
        var updated = await _adminService.UpdateUserRoleAsync(CurrentUserId, id, dto.Role, ct);
        return OkEnvelope(updated, "Papel atualizado com sucesso.");
    }

    [HttpPatch("usuarios/{id:guid}/status")]
    public async Task<ActionResult<ApiResponse<AdminUserSummaryDto>>> UpdateUserStatus(
        Guid id,
        [FromBody] UpdateUserStatusRequestDto dto,
        CancellationToken ct)
    {
        var updated = await _adminService.UpdateUserStatusAsync(CurrentUserId, id, dto.IsActive, ct);
        return OkEnvelope(updated, dto.IsActive ? "Conta ativada." : "Conta desativada.");
    }

    [HttpPost("usuarios/{id:guid}/confirmation-email")]
    public async Task<ActionResult<ApiResponse<ConfirmationEmailResultDto>>> SendConfirmationEmail(
        Guid id,
        CancellationToken ct)
    {
        var result = await _adminService.SendConfirmationEmailAsync(CurrentUserId, id, ct);
        return OkEnvelope(result, "E-mail de confirmação reenviado.");
    }

    [HttpGet("eventos")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<EventDto>>>> GetEvents(
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken ct)
    {
        var list = await _adminService.GetEventsAsync(search, status, ct);
        return OkEnvelope(list);
    }

    [HttpPut("eventos/{id:guid}")]
    public async Task<ActionResult<ApiResponse<EventDto>>> UpdateEvent(
        Guid id,
        [FromBody] UpdateEventRequestDto dto,
        CancellationToken ct)
    {
        var updated = await _adminService.UpdateEventAsync(CurrentUserId, id, dto, _eventoService, ct);
        return OkEnvelope(updated);
    }

    [HttpPatch("eventos/{id:guid}/cancelar")]
    public async Task<ActionResult<ApiResponse<EventDto>>> CancelEvent(
        Guid id,
        [FromBody] CancelEventRequestDto? dto,
        CancellationToken ct)
    {
        var updated = await _adminService.CancelEventAsync(CurrentUserId, id, dto?.Reason, ct);
        return OkEnvelope(updated);
    }

    [HttpDelete("eventos/{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> DeleteEvent(Guid id, CancellationToken ct)
    {
        await _adminService.DeleteEventAsync(CurrentUserId, id, ct);
        return OkEnvelope<object?>(null);
    }

    [HttpGet("certificados")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminCertificateItemDto>>>> GetCertificates(
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken ct)
    {
        var list = await _adminService.GetCertificatesAsync(search, status, ct);
        return OkEnvelope(list);
    }

    [HttpPatch("certificados/{id:guid}/revogar")]
    public async Task<ActionResult<ApiResponse<AdminCertificateItemDto>>> RevokeCertificate(
        Guid id,
        [FromBody] RevokeCertificateRequestDto? dto,
        CancellationToken ct)
    {
        var cert = await _adminService.RevokeCertificateAsync(CurrentUserId, id, dto?.Reason, ct);
        return OkEnvelope(cert);
    }

    [HttpPost("certificados/{id:guid}/reemitir")]
    public async Task<ActionResult<ApiResponse<AdminCertificateItemDto>>> ReissueCertificate(
        Guid id,
        CancellationToken ct)
    {
        var cert = await _adminService.ReissueCertificateAsync(CurrentUserId, id, ct);
        return OkEnvelope(cert);
    }

    [HttpGet("auditoria")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AuditLogEntryDto>>>> GetAuditLogs(
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var list = await _adminService.GetAuditLogsAsync(limit, ct);
        return OkEnvelope(list);
    }
}
