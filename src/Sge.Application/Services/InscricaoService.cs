using Microsoft.EntityFrameworkCore;
using Sge.Application.Abstractions;
using Sge.Application.DTOs;
using Sge.Domain.Common;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;

namespace Sge.Application.Services;

public sealed class InscricaoService
{
    private readonly ISgeDbContext _db;
    private readonly ITokenService _tokenService;
    private readonly IDateTimeProvider _clock;

    public InscricaoService(ISgeDbContext db, ITokenService tokenService, IDateTimeProvider clock)
    {
        _db = db;
        _tokenService = tokenService;
        _clock = clock;
    }

    public async Task<RegistrationDto> RegisterAsync(Guid userId, Guid eventId, CancellationToken ct = default)
    {
        return await _db.ExecuteAtomicAsync(async token =>
        {
            var ev = await _db.Eventos.FirstOrDefaultAsync(e => e.Id == eventId, token)
                ?? throw new NotFoundException("Evento não encontrado.");

            var alreadyActive = await _db.Inscricoes
                .AnyAsync(i => i.UsuarioId == userId && i.EventoId == eventId && i.Status != StatusInscricao.Cancelado, token);

            if (alreadyActive)
                throw new ConflictException("Você já está inscrito neste evento.");

            if (ev.Status != StatusEvento.Aberto || ev.VagasOcupadas >= ev.TotalVagas)
                throw new BusinessRuleException("Não há vagas disponíveis para este evento.");

            var now = _clock.UtcNow;
            ev.VagasOcupadas += 1;
            if (ev.VagasOcupadas >= ev.TotalVagas)
                ev.Status = StatusEvento.Esgotado;
            ev.AtualizadoEm = now;

            var inscricao = new Inscricao
            {
                Id = Guid.NewGuid(),
                UsuarioId = userId,
                EventoId = ev.Id,
                Status = StatusInscricao.Confirmado,
                CodigoTicket = _tokenService.GenerateTicketCode(),
                StatusPresenca = StatusPresenca.Pendente,
                CriadoEm = now,
                AtualizadoEm = now
            };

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
                reg.Status = StatusInscricao.Cancelado;
                reg.StatusPresenca = StatusPresenca.Ausente;
                reg.AtualizadoEm = now;

                if (reg.Evento is not null && reg.Evento.VagasOcupadas > 0)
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

    private static RegistrationDto MapRegistrationDto(Inscricao i, Evento? ev) => new()
    {
        Id = i.Id.ToString(),
        EventId = i.EventoId.ToString(),
        EventTitle = ev?.Titulo ?? "Evento IFCE",
        Date = (ev?.DataInicio ?? i.CriadoEm).ToString("dd/MM/yyyy"),
        Status = i.Status.ToApiString(),
        TicketCode = i.CodigoTicket
    };
}
