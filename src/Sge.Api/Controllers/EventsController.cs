using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sge.Application.Abstractions;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Application.Services;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;

namespace Sge.Api.Controllers;

[Route("api/events")]
public sealed class EventsController : ApiControllerBase
{
    private readonly EventoService _eventoService;
    private readonly PresencaService _presencaService;
    private readonly IPerformanceReportExporter _reportExporter;

    public EventsController(
        EventoService eventoService,
        PresencaService presencaService,
        IPerformanceReportExporter reportExporter)
    {
        _eventoService = eventoService;
        _presencaService = presencaService;
        _reportExporter = reportExporter;
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<EventDto>>>> GetAll(
        [FromQuery] EventFilterQuery query,
        CancellationToken ct)
    {
        var (items, total) = await _eventoService.GetEventsAsync(query, ct);
        Response.Headers["X-Total-Count"] = total.ToString();
        if (query.Page.HasValue) Response.Headers["X-Page"] = query.Page.Value.ToString();
        if (query.PageSize.HasValue) Response.Headers["X-Page-Size"] = query.PageSize.Value.ToString();
        return OkEnvelope(items);
    }

    [AllowAnonymous]
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<EventDto>>> GetById(Guid id, CancellationToken ct)
    {
        var item = await _eventoService.GetByIdAsync(id, ct);
        return OkEnvelope(item);
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpGet("{id:guid}/manage")]
    public async Task<ActionResult<ApiResponse<EventDto>>> GetForManagement(Guid id, CancellationToken ct)
    {
        var item = await _eventoService.GetForManagementAsync(id, CurrentUserId, CurrentUserRole, ct);
        return OkEnvelope(item);
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpGet("dashboard/stats")]
    public async Task<ActionResult<ApiResponse<DashboardStatsDto>>> GetDashboardStats(CancellationToken ct)
    {
        var stats = await _eventoService.GetDashboardStatsAsync(CurrentUserId, CurrentUserRole, ct);
        return OkEnvelope(stats);
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpGet("dashboard/performance")]
    public async Task<ActionResult<ApiResponse<PerformanceDashboardDto>>> GetPerformanceDashboard(
        [FromQuery] PerformanceDashboardFilterQuery filter,
        CancellationToken ct)
    {
        var dashboard = await _eventoService.GetPerformanceDashboardAsync(
            CurrentUserId, CurrentUserRole, filter, ct);
        return OkEnvelope(dashboard);
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpGet("dashboard/export")]
    public async Task<IActionResult> ExportPerformance(
        [FromQuery] PerformanceDashboardFilterQuery filter,
        [FromQuery] string format = "xlsx",
        CancellationToken ct = default)
    {
        var dashboard = await _eventoService.GetPerformanceDashboardAsync(
            CurrentUserId, CurrentUserRole, filter, ct);

        var normalizedFormat = format.Trim().ToLowerInvariant();
        if (normalizedFormat is not ("xlsx" or "csv"))
            throw new BusinessRuleException("Formato de exportação inválido. Use xlsx ou csv.");

        var year = filter.StartDateFrom?.Year.ToString() ?? DateTime.UtcNow.Year.ToString();
        var baseName = CurrentUserRole == PapelUsuario.Administrador
            ? $"indicadores_institucionais_{year}"
            : $"desempenho_professor_{year}";

        if (normalizedFormat == "csv")
        {
            var csv = _reportExporter.GenerateCsv(dashboard);
            return File(csv, "text/csv; charset=utf-8", $"{baseName}.csv");
        }

        var xlsx = _reportExporter.GenerateXlsx(dashboard, baseName);
        return File(xlsx, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{baseName}.xlsx");
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpGet("managed")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<EventDto>>>> GetManagedEvents(CancellationToken ct)
    {
        var events = await _eventoService.GetManagedEventsAsync(CurrentUserId, CurrentUserRole, ct);
        return OkEnvelope(events);
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpPost]
    public async Task<ActionResult<ApiResponse<EventDto>>> Create(
        [FromBody] CreateEventRequestDto dto,
        CancellationToken ct)
    {
        var created = await _eventoService.CreateAsync(CurrentUserId, dto, ct);
        return CreatedEnvelope(created, "Evento criado com sucesso.");
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ApiResponse<EventDto>>> Update(
        Guid id,
        [FromBody] UpdateEventRequestDto dto,
        CancellationToken ct)
    {
        var updated = await _eventoService.UpdateAsync(id, CurrentUserId, CurrentUserRole, dto, ct);
        return OkEnvelope(updated);
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpDelete("{id:guid}")]
    public async Task<ActionResult<ApiResponse<object?>>> Delete(Guid id, CancellationToken ct)
    {
        await _eventoService.DeleteAsync(id, CurrentUserId, CurrentUserRole, ct);
        return OkEnvelope<object?>(null);
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpGet("{eventId:guid}/qrcode")]
    public async Task<ActionResult<ApiResponse<EventQrCodeDto>>> GetQrCode(Guid eventId, CancellationToken ct)
    {
        var qr = await _presencaService.GetEventQrCodeAsync(eventId, CurrentUserId, CurrentUserRole, ct);
        return OkEnvelope(qr);
    }

    [Authorize(Policy = "ProfessorOrAbove")]
    [HttpPost("{eventId:guid}/qrcode")]
    public async Task<ActionResult<ApiResponse<EventQrCodeDto>>> GenerateQrCode(
        Guid eventId,
        [FromBody] GenerateQrCodeRequestDto? dto,
        CancellationToken ct)
    {
        var qr = await _presencaService.GenerateEventQrCodeAsync(
            eventId, CurrentUserId, CurrentUserRole, dto?.ForceGenerate ?? false, ct);
        return OkEnvelope(qr);
    }
}
