using Microsoft.EntityFrameworkCore;
using Sge.Application.Abstractions;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Domain.Common;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;

namespace Sge.Application.Services;

public sealed class InscricaoService
{
    private const int MaxTicketInsertAttempts = 3;
    private const int MaxTicketGenerationAttempts = 3;
    private const string TicketUniqueConstraintName = "ux_inscricoes_ticket";
    private const string ActiveRegistrationUniqueConstraintName = "ux_inscricoes_usuario_evento_ativa";

    private readonly ISgeDbContext _db;
    private readonly ITokenService _tokenService;
    private readonly IDateTimeProvider _clock;
    private readonly IUniqueConstraintViolationDetector _constraintViolationDetector;

    public InscricaoService(
        ISgeDbContext db,
        ITokenService tokenService,
        IDateTimeProvider clock,
        IUniqueConstraintViolationDetector constraintViolationDetector)
    {
        _db = db;
        _tokenService = tokenService;
        _clock = clock;
        _constraintViolationDetector = constraintViolationDetector;
    }

    public async Task<RegistrationDto> RegisterAsync(Guid userId, Guid eventId, CancellationToken ct = default)
    {
        for (var attempt = 1; attempt <= MaxTicketInsertAttempts; attempt++)
        {
            try
            {
                return await _db.ExecuteAtomicAsync(async token =>
                {
                    var ev = await _db.Eventos.FirstOrDefaultAsync(e => e.Id == eventId, token)
                        ?? throw new NotFoundException("Evento não encontrado.");

                    var alreadyActive = await _db.Inscricoes
                        .Where(InscricaoRules.AtivaPredicate)
                        .AnyAsync(i => i.UsuarioId == userId && i.EventoId == eventId, token);

                    if (alreadyActive)
                        throw new ConflictException("Você já está inscrito neste evento.");

                    var calculatedOccupied = await _db.Inscricoes
                        .Where(InscricaoRules.ConsomeVagaPredicate)
                        .CountAsync(i => i.EventoId == eventId, token);
                    if (ev.VagasOcupadas != calculatedOccupied)
                        throw new ConflictException("O contador de vagas diverge das inscrições confirmadas. Consulte a auditoria de vagas antes de reservar.");

                    if (ev.Status != StatusEvento.Aberto || calculatedOccupied >= ev.TotalVagas)
                        throw new BusinessRuleException("Não há vagas disponíveis para este evento.");

                    var now = _clock.UtcNow;
                    var ticketCode = await GenerateAvailableTicketCodeAsync(token);
                    var inscricao = new Inscricao
                    {
                        Id = Guid.NewGuid(),
                        UsuarioId = userId,
                        EventoId = ev.Id,
                        Status = StatusInscricao.Confirmado,
                        CodigoTicket = ticketCode,
                        StatusPresenca = StatusPresenca.Pendente,
                        CriadoEm = now,
                        AtualizadoEm = now
                    };

                    if (InscricaoRules.ConsomeVaga(inscricao.Status))
                    {
                        ev.VagasOcupadas += 1;
                        if (ev.VagasOcupadas >= ev.TotalVagas)
                            ev.Status = StatusEvento.Esgotado;
                        ev.AtualizadoEm = now;
                    }

                    _db.Inscricoes.Add(inscricao);

                    try
                    {
                        await _db.SaveChangesAsync(token);
                    }
                    catch (DbUpdateConcurrencyException)
                    {
                        throw new ConflictException("Conflito de concorrência ao reservar vaga. Tente novamente.");
                    }

                    return MapRegistrationDto(inscricao, ev);
                }, ct);
            }
            catch (DbUpdateException ex) when (_constraintViolationDetector.IsViolation(ex, ActiveRegistrationUniqueConstraintName))
            {
                _db.ClearChangeTracker();
                throw new ConflictException("Você já está inscrito neste evento.");
            }
            catch (DbUpdateException ex) when (_constraintViolationDetector.IsViolation(ex, TicketUniqueConstraintName))
            {
                _db.ClearChangeTracker();
                if (attempt == MaxTicketInsertAttempts)
                    throw new ConflictException("Não foi possível gerar um ticket exclusivo. Tente novamente.");
            }
        }

        throw new ConflictException("Não foi possível gerar um ticket exclusivo. Tente novamente.");
    }

    public async Task<IReadOnlyList<RegistrationDto>> GetMyRegistrationsAsync(Guid userId, CancellationToken ct = default)
    {
        var items = await _db.Inscricoes
            .AsNoTracking()
            .Include(i => i.Evento)
            .Where(i => i.UsuarioId == userId)
            .OrderByDescending(i => i.CriadoEm)
            .ToListAsync(ct);

        return items.Select(i => MapRegistrationDto(i, i.Evento)).ToList();
    }

    public async Task<PaginatedResult<StudentParticipationDto>> GetMyParticipationsAsync(
        Guid userId, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var eligible = _db.Inscricoes.AsNoTracking()
            .Where(i => i.UsuarioId == userId && i.Status == StatusInscricao.Confirmado &&
                        i.StatusPresenca != StatusPresenca.Ausente && i.CheckInEm != null &&
                        i.CheckInEm <= _clock.UtcNow && i.Evento != null &&
                        i.Evento.DataFim <= _clock.UtcNow && i.Evento.Status != StatusEvento.Cancelado)
            .Select(i => new { i.EventoId, StartDate = i.Evento!.DataInicio });
        var total = await eligible.Select(i => i.EventoId).Distinct().CountAsync(ct);
        var pageEventIds = await eligible
            .Distinct()
            .OrderByDescending(i => i.StartDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(i => i.EventoId)
            .ToListAsync(ct);

        var registrations = pageEventIds.Count == 0 ? new List<Inscricao>() : await _db.Inscricoes.AsNoTracking()
            .Include(i => i.Evento).ThenInclude(e => e!.Organizador)
            .Include(i => i.Certificado)
            .Where(i => i.UsuarioId == userId && pageEventIds.Contains(i.EventoId) &&
                        i.Status == StatusInscricao.Confirmado && i.StatusPresenca != StatusPresenca.Ausente &&
                        i.CheckInEm != null && i.CheckInEm <= _clock.UtcNow && i.Evento != null &&
                        i.Evento.DataFim <= _clock.UtcNow && i.Evento.Status != StatusEvento.Cancelado)
            .OrderByDescending(i => i.StatusPresenca == StatusPresenca.Presente)
            .ThenByDescending(i => i.CheckInEm)
            .ToListAsync(ct);

        var items = registrations.GroupBy(i => i.EventoId).Select(group => group.First()).Select(i => new StudentParticipationDto
        {
            EventId = i.EventoId.ToString(),
            Title = i.Evento!.Titulo,
            Description = i.Evento.Descricao,
            StartDate = i.Evento.DataInicio,
            EndDate = i.Evento.DataFim,
            Location = i.Evento.Local,
            Modality = i.Evento.Modalidade.ToApiString(),
            OrganizerName = i.Evento.Organizador?.Nome ?? "Docente IFCE",
            AttendanceStatus = i.StatusPresenca == StatusPresenca.Presente ? "presente_aprovada" : "aguardando_validacao",
            CertificateStatus = i.StatusPresenca != StatusPresenca.Presente ? "aguardando_validacao" :
                i.Certificado?.Status == StatusCertificado.Valido ? "disponivel" :
                i.Certificado?.Status == StatusCertificado.Revogado ? "revogado" : "indisponivel",
            CertificateId = i.Certificado?.Status == StatusCertificado.Valido ? i.Certificado.Id.ToString() : null
        }).ToList();

        return new PaginatedResult<StudentParticipationDto>
        {
            Items = items,
            Total = total,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<TicketDetailsDto> GetTicketAsync(Guid registrationId, Guid actorId, PapelUsuario actorRole, CancellationToken ct = default)
    {
        var reg = await _db.Inscricoes
            .AsNoTracking()
            .Include(i => i.Evento)
            .Include(i => i.Usuario)
            .FirstOrDefaultAsync(i => i.Id == registrationId, ct)
            ?? throw new NotFoundException("Inscrição não encontrada.");

        if (reg.UsuarioId != actorId && actorRole != PapelUsuario.Administrador)
            throw new ForbiddenException("Você não possui permissão para visualizar este ticket.");

        var ev = reg.Evento;
        var participant = reg.Usuario;

        return new TicketDetailsDto
        {
            Id = reg.Id.ToString(),
            Organizer = "IFCE - Campus Cedro",
            Year = (ev?.DataInicio ?? reg.CriadoEm).Year.ToString(),
            EventTitle = ev?.Titulo ?? "Evento IFCE",
            EventDescription = ev?.Descricao,
            Date = (ev?.DataInicio ?? reg.CriadoEm).ToString("dd/MM/yyyy"),
            Time = ev is null
                ? "08:00"
                : $"{ev.DataInicio.ToLocalTime():HH:mm} às {ev.DataFim.ToLocalTime():HH:mm}",
            Location = ev?.Local ?? "Auditório Principal - Campus Cedro",
            StatusLabel = reg.Status == StatusInscricao.Confirmado ? "Confirmado" : reg.Status.ToApiString(),
            TicketNumber = reg.CodigoTicket,
            ParticipantName = participant?.Nome ?? string.Empty,
            ParticipantMatricula = participant?.Matricula ?? participant?.Siape ?? "---"
        };
    }

    public async Task<RegistrationDto> CancelAsync(Guid registrationId, Guid actorId, PapelUsuario actorRole, CancellationToken ct = default)
    {
        return await _db.ExecuteAtomicAsync(async token =>
        {
            var reg = await _db.Inscricoes
                .Include(i => i.Evento)
                .FirstOrDefaultAsync(i => i.Id == registrationId, token)
                ?? throw new NotFoundException("Inscrição não encontrada.");

            if (reg.UsuarioId != actorId && actorRole != PapelUsuario.Administrador)
                throw new ForbiddenException("Você não possui permissão para cancelar esta inscrição.");

            var hasCertificate = await _db.Certificados
                .AnyAsync(c => c.InscricaoId == reg.Id && c.Status == StatusCertificado.Valido, token);

            if (hasCertificate)
                throw new ConflictException("Não é possível cancelar uma inscrição que já possui certificado emitido.");

            if (reg.Status != StatusInscricao.Cancelado)
            {
                var now = _clock.UtcNow;
                var consumesVacancy = InscricaoRules.ConsomeVaga(reg.Status);
                reg.Status = StatusInscricao.Cancelado;
                reg.StatusPresenca = StatusPresenca.Ausente;
                reg.AtualizadoEm = now;

                if (consumesVacancy && reg.Evento is not null && reg.Evento.VagasOcupadas > 0)
                {
                    reg.Evento.VagasOcupadas -= 1;
                    if (reg.Evento.Status == StatusEvento.Esgotado && reg.Evento.VagasOcupadas < reg.Evento.TotalVagas)
                        reg.Evento.Status = StatusEvento.Aberto;
                    reg.Evento.AtualizadoEm = now;
                }

                await _db.SaveChangesAsync(token);
            }

            return MapRegistrationDto(reg, reg.Evento);
        }, ct);
    }

    private async Task<string> GenerateAvailableTicketCodeAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < MaxTicketGenerationAttempts; attempt++)
        {
            var code = _tokenService.GenerateTicketCode();
            var exists = await _db.Inscricoes.AnyAsync(i => i.CodigoTicket == code, ct);
            if (!exists)
                return code;
        }

        throw new ConflictException("Não foi possível gerar um ticket exclusivo. Tente novamente.");
    }

    private static RegistrationDto MapRegistrationDto(Inscricao i, Evento? ev) => new()
    {
        Id = i.Id.ToString(),
        EventId = i.EventoId.ToString(),
        EventTitle = ev?.Titulo ?? "Evento IFCE",
        Date = (ev?.DataInicio ?? i.CriadoEm).ToString("dd/MM/yyyy"),
        Status = i.Status.ToApiString(),
        TicketCode = i.CodigoTicket,
        MeetingUrl = ev is not null && ev.Status != StatusEvento.Cancelado &&
                     i.Status == StatusInscricao.Confirmado ? ev.LinkReuniao : null
    };
}
