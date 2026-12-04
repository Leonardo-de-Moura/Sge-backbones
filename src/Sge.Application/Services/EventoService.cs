using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Sge.Application.Abstractions;
using Sge.Application.DTOs;
using Sge.Domain.Common;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;

namespace Sge.Application.Services;

public sealed class EventoService
{
    private static readonly CultureInfo PtBrCulture = new("pt-BR");

    private readonly ISgeDbContext _db;
    private readonly IDateTimeProvider _clock;

    public EventoService(ISgeDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<(IReadOnlyList<EventDto> Items, int Total)> GetEventsAsync(EventFilterQuery query, CancellationToken ct = default)
    {
        var q = _db.Eventos
            .AsNoTracking()
            .Include(e => e.Organizador)
            .Include(e => e.Atividades.OrderBy(a => a.Ordem))
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            q = q.Where(e =>
                e.Titulo.ToLower().Contains(term) ||
                e.Descricao.ToLower().Contains(term) ||
                e.Local.ToLower().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(query.Category) &&
            !string.Equals(query.Category.Trim(), "Todos", StringComparison.OrdinalIgnoreCase))
        {
            var cat = query.Category.Trim().ToLowerInvariant();
            q = q.Where(e => e.Categoria.ToLower() == cat);
        }

        if (!string.IsNullOrWhiteSpace(query.Modality) &&
            DomainMappings.TryParseModalidade(query.Modality, out var mod))
        {
            q = q.Where(e => e.Modalidade == mod);
        }

        if (!string.IsNullOrWhiteSpace(query.Status) &&
            DomainMappings.TryParseStatusEvento(query.Status, out var status))
        {
            q = q.Where(e => e.Status == status);
        }

        var total = await q.CountAsync(ct);
        q = q.OrderBy(e => e.DataInicio);

        if (query.Page is > 0 && query.PageSize is > 0)
        {
            var pageSize = Math.Min(100, query.PageSize.Value);
            q = q.Skip((query.Page.Value - 1) * pageSize).Take(pageSize);
        }

        var list = await q.ToListAsync(ct);
        return (list.Select(MapEventDto).ToList(), total);
    }

    public async Task<EventDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var ev = await _db.Eventos
            .AsNoTracking()
            .Include(e => e.Organizador)
            .Include(e => e.Atividades.OrderBy(a => a.Ordem))
            .FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new NotFoundException("Evento não encontrado.");

        return MapEventDto(ev);
    }

    public async Task<DashboardStatsDto> GetDashboardStatsAsync(Guid actorId, PapelUsuario actorRole, CancellationToken ct = default)
    {
        var eventsQuery = _db.Eventos.AsNoTracking().AsQueryable();
        if (actorRole != PapelUsuario.Administrador)
        {
            eventsQuery = eventsQuery.Where(e => e.OrganizadorId == actorId);
        }

        var managedEventIds = await eventsQuery.Select(e => e.Id).ToListAsync(ct);
        var eventsList = await eventsQuery.ToListAsync(ct);

        var activeRegs = await _db.Inscricoes
            .AsNoTracking()
            .Where(i => managedEventIds.Contains(i.EventoId) && i.Status != StatusInscricao.Cancelado)
            .ToListAsync(ct);

        var today = _clock.UtcNow.UtcDateTime.Date;
        var todayCount = activeRegs.Count(i => i.CriadoEm.UtcDateTime.Date == today);
        var presentCount = activeRegs.Count(i => i.StatusPresenca == StatusPresenca.Presente);
        var attendancePct = activeRegs.Count > 0 ? (int)Math.Round(presentCount * 100.0 / activeRegs.Count) : 0;

        var certs = await _db.Certificados
            .AsNoTracking()
            .Where(c => managedEventIds.Contains(c.EventoId))
            .ToListAsync(ct);

        var issuedRegIds = certs.Where(c => c.Status == StatusCertificado.Valido).Select(c => c.InscricaoId).ToHashSet();
        var pendingCerts = activeRegs.Count(i => i.StatusPresenca == StatusPresenca.Presente && !issuedRegIds.Contains(i.Id));

        return new DashboardStatsDto
        {
            EventsUnderManagement = eventsList.Count,
            ActiveEventsCount = eventsList.Count(e => e.Status == StatusEvento.Aberto),
            TotalEnrolledCount = eventsList.Sum(e => e.VagasOcupadas),
            TodayNewEnrolledCount = todayCount,
            ConfirmedAttendancePercentage = attendancePct,
            IssuedCertificatesCount = issuedRegIds.Count,
            PendingCertificatesCount = pendingCerts
        };
    }

    public async Task<EventDto> CreateAsync(Guid organizerId, CreateEventRequestDto dto, CancellationToken ct = default)
    {
        if (!DomainMappings.TryParseModalidade(dto.Modality, out var modality))
            throw new BusinessRuleException("Modalidade inválida.");

        var hours = ExtractHours(dto.Workload);
        if (hours <= 0)
            throw new BusinessRuleException("Carga horária deve conter número positivo de horas.");

        var start = dto.StartDate.ToUniversalTime();
        var end = (dto.EndDate ?? dto.StartDate).ToUniversalTime();
        if (end < start)
            throw new BusinessRuleException("A data de término não pode ser anterior ao início.");

        var now = _clock.UtcNow;
        var entity = new Evento
        {
            Id = Guid.NewGuid(),
            OrganizadorId = organizerId,
            Titulo = dto.Title.Trim(),
            Descricao = dto.Description.Trim(),
            Categoria = dto.Category.Trim(),
            Modalidade = modality,
            DataInicio = start,
            DataFim = end,
            RotuloDiaMes = string.IsNullOrWhiteSpace(dto.DayMonth)
                ? FormatDayMonth(start)
                : dto.DayMonth.Trim().ToUpperInvariant(),
            CargaHoraria = dto.Workload.Trim(),
            CargaHorariaHoras = hours,
            Local = dto.Location.Trim(),
            TotalVagas = dto.TotalSlots,
            VagasOcupadas = 0,
            Status = StatusEvento.Aberto,
            ImagemUrl = string.IsNullOrWhiteSpace(dto.ImageUrl) ? null : dto.ImageUrl.Trim(),
            CriadoEm = now,
            AtualizadoEm = now
        };

        if (dto.Activities is { Count: > 0 })
        {
            var order = 1;
            foreach (var act in dto.Activities)
            {
                entity.Atividades.Add(new AtividadeEvento
                {
                    Id = Guid.NewGuid(),
                    EventoId = entity.Id,
                    Titulo = act.Title.Trim(),
                    Horario = act.Time.Trim(),
                    Palestrante = act.Speaker?.Trim(),
                    Local = act.Location?.Trim(),
                    Ordem = order++
                });
            }
        }

        _db.Eventos.Add(entity);
        await _db.SaveChangesAsync(ct);

        return await GetByIdAsync(entity.Id, ct);
    }

    public async Task<EventDto> UpdateAsync(
        Guid eventId,
        Guid actorId,
        PapelUsuario actorRole,
        UpdateEventRequestDto dto,
        CancellationToken ct = default)
    {
        var ev = await _db.Eventos
            .Include(e => e.Organizador)
            .Include(e => e.Atividades)
            .FirstOrDefaultAsync(e => e.Id == eventId, ct)
            ?? throw new NotFoundException("Evento não encontrado.");

        EnsureOwnerOrAdmin(ev, actorId, actorRole);

        if (dto.Title is not null) ev.Titulo = dto.Title.Trim();
        if (dto.Description is not null) ev.Descricao = dto.Description.Trim();
        if (dto.Category is not null) ev.Categoria = dto.Category.Trim();
        if (dto.Modality is not null)
        {
            if (!DomainMappings.TryParseModalidade(dto.Modality, out var mod))
                throw new BusinessRuleException("Modalidade inválida.");
            ev.Modalidade = mod;
        }
        if (dto.StartDate.HasValue) ev.DataInicio = dto.StartDate.Value.ToUniversalTime();
        if (dto.EndDate.HasValue) ev.DataFim = dto.EndDate.Value.ToUniversalTime();
        if (ev.DataFim < ev.DataInicio)
            throw new BusinessRuleException("A data de término não pode ser anterior ao início.");

        if (dto.Workload is not null)
        {
            var hours = ExtractHours(dto.Workload);
            if (hours <= 0) throw new BusinessRuleException("Carga horária inválida.");
            ev.CargaHoraria = dto.Workload.Trim();
            ev.CargaHorariaHoras = hours;
        }
        if (dto.Location is not null) ev.Local = dto.Location.Trim();
        if (dto.DayMonth is not null) ev.RotuloDiaMes = dto.DayMonth.Trim().ToUpperInvariant();
        else if (dto.StartDate.HasValue) ev.RotuloDiaMes = FormatDayMonth(ev.DataInicio);

        if (dto.TotalSlots.HasValue)
        {
            if (dto.TotalSlots.Value < ev.VagasOcupadas)
                throw new ConflictException($"Não é possível reduzir as vagas para {dto.TotalSlots.Value} pois já existem {ev.VagasOcupadas} inscritos.");
            ev.TotalVagas = dto.TotalSlots.Value;
            if (ev.Status == StatusEvento.Esgotado && ev.VagasOcupadas < ev.TotalVagas)
                ev.Status = StatusEvento.Aberto;
            else if (ev.Status == StatusEvento.Aberto && ev.VagasOcupadas >= ev.TotalVagas)
                ev.Status = StatusEvento.Esgotado;
        }

        if (dto.Status is not null)
        {
            if (!DomainMappings.TryParseStatusEvento(dto.Status, out var st))
                throw new BusinessRuleException("Status inválido.");
            ev.Status = st;
        }

        if (dto.ImageUrl is not null) ev.ImagemUrl = string.IsNullOrWhiteSpace(dto.ImageUrl) ? null : dto.ImageUrl.Trim();
        ev.AtualizadoEm = _clock.UtcNow;

        await _db.SaveChangesAsync(ct);
        return MapEventDto(ev);
    }

    public async Task DeleteAsync(Guid eventId, Guid actorId, PapelUsuario actorRole, CancellationToken ct = default)
    {
        var ev = await _db.Eventos.FirstOrDefaultAsync(e => e.Id == eventId, ct)
            ?? throw new NotFoundException("Evento não encontrado.");

        EnsureOwnerOrAdmin(ev, actorId, actorRole);

        var hasValidCertificates = await _db.Certificados
            .AnyAsync(c => c.EventoId == eventId && c.Status == StatusCertificado.Valido, ct);

        if (hasValidCertificates && actorRole != PapelUsuario.Administrador)
            throw new ConflictException("Não é possível excluir um evento que já possui certificados emitidos.");

        var now = _clock.UtcNow;
        ev.ExcluidoEm = now;
        ev.AtualizadoEm = now;
        await _db.SaveChangesAsync(ct);
    }

    public static void EnsureOwnerOrAdmin(Evento ev, Guid actorId, PapelUsuario actorRole)
    {
        if (actorRole == PapelUsuario.Administrador) return;
        if (ev.OrganizadorId != actorId)
            throw new ForbiddenException("Apenas o professor organizador do evento ou um administrador pode gerenciar este recurso.");
    }

    private static int ExtractHours(string? workload)
    {
        if (string.IsNullOrWhiteSpace(workload)) return 0;
        var m = Regex.Match(workload, @"\d+");
        return m.Success && int.TryParse(m.Value, out var h) ? h : 0;
    }

    private static string FormatDayMonth(DateTimeOffset dt)
        => dt.ToString("dd MMM", PtBrCulture).Replace(".", string.Empty).ToUpperInvariant();

    public static EventDto MapEventDto(Evento ev) => new()
    {
        Id = ev.Id.ToString(),
        Title = ev.Titulo,
        Description = ev.Descricao,
        Category = ev.Categoria,
        Modality = ev.Modalidade.ToApiString(),
        StartDate = ev.DataInicio,
        EndDate = ev.DataFim,
        DayMonth = ev.RotuloDiaMes ?? FormatDayMonth(ev.DataInicio),
        Workload = ev.CargaHoraria,
        Location = ev.Local,
        TotalSlots = ev.TotalVagas,
        EnrolledSlots = ev.VagasOcupadas,
        Status = ev.Status.ToApiString(),
        ImageUrl = ev.ImagemUrl,
        OrganizerId = ev.OrganizadorId.ToString(),
        OrganizerName = ev.Organizador?.Nome ?? "Docente IFCE",
        OrganizerEmail = ev.Organizador?.Email ?? string.Empty,
        Activities = ev.Atividades
            .OrderBy(a => a.Ordem)
            .Select(a => new ActivityDto
            {
                Id = a.Id.ToString(),
                Title = a.Titulo,
                Time = a.Horario,
                Speaker = a.Palestrante,
                Location = a.Local
            })
            .ToList()
    };
}
