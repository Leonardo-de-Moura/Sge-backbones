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
        if (actorRole != PapelUsuario.Professor && actorRole != PapelUsuario.Administrador)
            throw new ForbiddenException("Apenas professores e administradores podem consultar indicadores.");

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

    public async Task<PerformanceDashboardDto> GetPerformanceDashboardAsync(
        Guid actorId,
        PapelUsuario actorRole,
        PerformanceDashboardFilterQuery filter,
        CancellationToken ct = default)
    {
        if (actorRole != PapelUsuario.Professor && actorRole != PapelUsuario.Administrador)
            throw new ForbiddenException("Apenas professores e administradores podem consultar indicadores.");

        if (filter.StartDateFrom.HasValue && filter.StartDateTo.HasValue &&
            filter.StartDateFrom.Value > filter.StartDateTo.Value)
        {
            throw new BusinessRuleException("A data inicial não pode ser posterior à data final.");
        }

        var eventsQuery = _db.Eventos.AsNoTracking().AsQueryable();
        if (actorRole == PapelUsuario.Professor)
        {
            eventsQuery = eventsQuery.Where(e => e.OrganizadorId == actorId);
        }
        else if (actorRole == PapelUsuario.Administrador && filter.OrganizerId.HasValue)
        {
            eventsQuery = eventsQuery.Where(e => e.OrganizadorId == filter.OrganizerId.Value);
        }

        if (filter.EventId.HasValue)
            eventsQuery = eventsQuery.Where(e => e.Id == filter.EventId.Value);
        if (filter.StartDateFrom.HasValue)
            eventsQuery = eventsQuery.Where(e => e.DataInicio >= filter.StartDateFrom.Value);
        if (filter.StartDateTo.HasValue)
            eventsQuery = eventsQuery.Where(e => e.DataInicio <= filter.StartDateTo.Value);
        if (!string.IsNullOrWhiteSpace(filter.Category) &&
            !string.Equals(filter.Category.Trim(), "Todos", StringComparison.OrdinalIgnoreCase))
        {
            var category = filter.Category.Trim().ToLowerInvariant();
            eventsQuery = eventsQuery.Where(e => e.Categoria.ToLower() == category);
        }
        if (!string.IsNullOrWhiteSpace(filter.Status) &&
            !string.Equals(filter.Status.Trim(), "Todos", StringComparison.OrdinalIgnoreCase))
        {
            if (!DomainMappings.TryParseStatusEvento(filter.Status, out var status))
                throw new BusinessRuleException("Situação de evento inválida.");
            eventsQuery = eventsQuery.Where(e => e.Status == status);
        }

        var events = await eventsQuery
            .OrderBy(e => e.DataInicio)
            .Select(e => new
            {
                e.Id,
                e.Titulo,
                e.Categoria,
                e.Status,
                e.DataInicio,
                e.DataFim,
                e.Local,
                e.TotalVagas
            })
            .ToListAsync(ct);

        var eventIds = events.Select(e => e.Id).ToList();
        var registrations = eventIds.Count == 0
            ? new List<PerformanceRegistrationRow>()
            : await _db.Inscricoes
                .AsNoTracking()
                .Where(i => eventIds.Contains(i.EventoId) && i.Status != StatusInscricao.Cancelado)
                .Select(i => new PerformanceRegistrationRow
                {
                    EventId = i.EventoId,
                    CreatedAt = i.CriadoEm,
                    Status = i.Status,
                    AttendanceStatus = i.StatusPresenca
                })
                .ToListAsync(ct);

        var registrationsByEvent = registrations
            .GroupBy(r => r.EventId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var eventMetrics = events.Select(ev =>
        {
            registrationsByEvent.TryGetValue(ev.Id, out var eventRegistrations);
            eventRegistrations ??= new List<PerformanceRegistrationRow>();
            var confirmed = eventRegistrations.Where(r => r.Status == StatusInscricao.Confirmado).ToList();
            var attendance = confirmed.Count(r => r.AttendanceStatus == StatusPresenca.Presente);
            var attendanceRate = Percentage(attendance, confirmed.Count);
            var occupancyRate = Percentage(confirmed.Count, ev.TotalVagas);

            return new EventPerformanceDto
            {
                Id = ev.Id.ToString(),
                Title = ev.Titulo,
                Category = ev.Categoria,
                Status = ev.Status.ToApiString(),
                StartDate = ev.DataInicio,
                Location = ev.Local,
                TotalSlots = ev.TotalVagas,
                Registrations = eventRegistrations.Count,
                ConfirmedParticipants = confirmed.Count,
                AttendanceCount = attendance,
                AttendanceRate = attendanceRate,
                OccupancyRate = occupancyRate
            };
        }).ToList();

        var confirmedParticipants = eventMetrics.Sum(e => e.ConfirmedParticipants);
        var attendanceCount = eventMetrics.Sum(e => e.AttendanceCount);
        var totalCapacity = events
            .Where(e => e.Status != StatusEvento.Cancelado)
            .Sum(e => e.TotalVagas);
        var now = _clock.UtcNow;

        var professors = actorRole == PapelUsuario.Administrador
            ? await _db.Usuarios.AsNoTracking()
                .Where(u => u.Papel == PapelUsuario.Professor && u.Ativo)
                .OrderBy(u => u.Nome)
                .Select(u => new ProfessorFilterOptionDto { Id = u.Id.ToString(), Name = u.Nome })
                .ToListAsync(ct)
            : new List<ProfessorFilterOptionDto>();

        return new PerformanceDashboardDto
        {
            TotalEvents = events.Count,
            UpcomingEvents = events.Count(e => e.DataInicio > now && e.Status != StatusEvento.Cancelado),
            CompletedEvents = events.Count(e => e.DataFim < now && e.Status != StatusEvento.Cancelado),
            TotalRegistrations = registrations.Count,
            ConfirmedParticipants = confirmedParticipants,
            AttendanceCount = attendanceCount,
            AttendanceRate = Percentage(attendanceCount, confirmedParticipants),
            OccupancyRate = Percentage(confirmedParticipants, totalCapacity),
            Events = eventMetrics,
            RegistrationTrend = registrations
                .GroupBy(r => new { r.CreatedAt.Year, r.CreatedAt.Month })
                .OrderBy(group => group.Key.Year)
                .ThenBy(group => group.Key.Month)
                .Select(group =>
                {
                    var confirmed = group.Where(r => r.Status == StatusInscricao.Confirmado).ToList();
                    return new RegistrationTrendDto
                    {
                        Period = $"{group.Key.Year:D4}-{group.Key.Month:D2}",
                        Registrations = group.Count(),
                        ConfirmedParticipants = confirmed.Count,
                        AttendanceCount = confirmed.Count(r => r.AttendanceStatus == StatusPresenca.Presente)
                    };
                })
                .ToList(),
            Categories = eventMetrics
                .GroupBy(e => e.Category)
                .OrderByDescending(group => group.Count())
                .Select(group => new PerformanceDimensionDto { Name = group.Key, Count = group.Count() })
                .ToList(),
            Locations = eventMetrics
                .GroupBy(e => string.IsNullOrWhiteSpace(e.Location) ? "Não informado" : e.Location.Trim())
                .OrderByDescending(group => group.Count())
                .Select(group => new PerformanceDimensionDto { Name = group.Key, Count = group.Count() })
                .ToList(),
            Professors = professors
        };
    }

    public async Task<IReadOnlyList<EventDto>> GetManagedEventsAsync(
        Guid actorId,
        PapelUsuario actorRole,
        CancellationToken ct = default)
    {
        if (actorRole != PapelUsuario.Professor && actorRole != PapelUsuario.Administrador)
            throw new ForbiddenException("Apenas professores e administradores podem consultar eventos gerenciados.");

        var eventsQuery = _db.Eventos
            .AsNoTracking()
            .Include(e => e.Organizador)
            .Include(e => e.Atividades.OrderBy(a => a.Ordem))
            .AsQueryable();

        if (actorRole == PapelUsuario.Professor)
            eventsQuery = eventsQuery.Where(e => e.OrganizadorId == actorId);

        var events = await eventsQuery.OrderBy(e => e.DataInicio).ToListAsync(ct);
        return events.Select(MapEventDto).ToList();
    }

    private static decimal Percentage(int numerator, int denominator)
        => denominator > 0 ? Math.Round(numerator * 100m / denominator, 1) : 0m;

    private sealed class PerformanceRegistrationRow
    {
        public Guid EventId { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public StatusInscricao Status { get; init; }
        public StatusPresenca AttendanceStatus { get; init; }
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

        if (dto.Activities is { Count: > 0 })
            ValidateAndNormalizeActivities(dto.Activities, start, end);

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
                    Descricao = string.IsNullOrWhiteSpace(act.Description) ? null : act.Description.Trim(),
                    Tipo = string.IsNullOrWhiteSpace(act.Type) ? null : act.Type.Trim(),
                    Horario = string.IsNullOrWhiteSpace(act.Time)
                        ? FormatActivityTime(act.StartDate, act.EndDate)
                        : act.Time.Trim(),
                    DataInicio = act.StartDate?.ToUniversalTime(),
                    DataFim = act.EndDate?.ToUniversalTime(),
                    Palestrante = act.Speaker?.Trim(),
                    Local = act.Location?.Trim(),
                    VagasDisponiveis = act.AvailableSlots,
                    Ordem = act.Order > 0 ? act.Order : order++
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

        if (dto.Activities is not null)
        {
            ValidateAndNormalizeActivities(dto.Activities, ev.DataInicio, ev.DataFim);
            ev.Atividades.Clear();
            foreach (var act in dto.Activities.OrderBy(a => a.Order).ThenBy(a => a.StartDate))
            {
                ev.Atividades.Add(new AtividadeEvento
                {
                    Id = Guid.TryParse(act.Id, out var existingId) ? existingId : Guid.NewGuid(),
                    EventoId = ev.Id,
                    Titulo = act.Title.Trim(),
                    Descricao = string.IsNullOrWhiteSpace(act.Description) ? null : act.Description.Trim(),
                    Tipo = string.IsNullOrWhiteSpace(act.Type) ? null : act.Type.Trim(),
                    Horario = string.IsNullOrWhiteSpace(act.Time)
                        ? FormatActivityTime(act.StartDate, act.EndDate)
                        : act.Time.Trim(),
                    DataInicio = act.StartDate?.ToUniversalTime(),
                    DataFim = act.EndDate?.ToUniversalTime(),
                    Palestrante = act.Speaker?.Trim(),
                    Local = act.Location?.Trim(),
                    VagasDisponiveis = act.AvailableSlots,
                    Ordem = act.Order
                });
            }
        }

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

    private static void ValidateAndNormalizeActivities(
        IReadOnlyList<CreateActivityDto> activities,
        DateTimeOffset eventStart,
        DateTimeOffset eventEnd)
    {
        var seenIds = new HashSet<Guid>();
        for (var i = 0; i < activities.Count; i++)
        {
            var activity = activities[i];
            if (string.IsNullOrWhiteSpace(activity.Title))
                throw new BusinessRuleException("Toda atividade deve possuir título.");
            if (activity.AvailableSlots is < 1)
                throw new BusinessRuleException("As vagas da atividade devem ser pelo menos 1.");

            if (!string.IsNullOrWhiteSpace(activity.Id) &&
                Guid.TryParse(activity.Id, out var activityId) &&
                !seenIds.Add(activityId))
                throw new BusinessRuleException("A lista contém uma atividade duplicada.");

            if (activity.StartDate.HasValue)
            {
                var start = activity.StartDate.Value.ToUniversalTime();
                if (start < eventStart || start > eventEnd)
                    throw new BusinessRuleException("A data da atividade deve estar dentro do período do evento.");
                if (activity.EndDate.HasValue)
                {
                    var end = activity.EndDate.Value.ToUniversalTime();
                    if (end < start)
                        throw new BusinessRuleException("O término da atividade não pode ser anterior ao início.");
                    if (end > eventEnd)
                        throw new BusinessRuleException("A atividade não pode terminar depois do evento.");
                }
            }

            if (activity.Order < 1)
                activity.Order = i + 1;
        }
    }

    private static string FormatActivityTime(DateTimeOffset? start, DateTimeOffset? end)
    {
        if (!start.HasValue) return "Horário a definir";
        var startText = start.Value.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        if (!end.HasValue) return startText;
        var endText = end.Value.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        return $"{startText} - {endText}";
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
                Description = a.Descricao,
                Type = a.Tipo,
                StartDate = a.DataInicio,
                EndDate = a.DataFim,
                Speaker = a.Palestrante,
                Location = a.Local,
                AvailableSlots = a.VagasDisponiveis,
                Order = a.Ordem
            })
            .ToList()
    };
}
