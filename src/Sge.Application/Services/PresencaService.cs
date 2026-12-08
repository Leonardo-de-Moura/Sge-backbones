using Microsoft.EntityFrameworkCore;
using Sge.Application.Abstractions;
using Sge.Application.DTOs;
using Sge.Domain.Common;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;

namespace Sge.Application.Services;

public sealed class PresencaService
{
    private readonly ISgeDbContext _db;
    private readonly ITokenService _tokenService;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditService? _audit;

    public PresencaService(ISgeDbContext db, ITokenService tokenService, IDateTimeProvider clock, IAuditService? audit = null)
    {
        _db = db;
        _tokenService = tokenService;
        _clock = clock;
        _audit = audit;
    }

    public async Task<EventQrCodeDto> GetEventQrCodeAsync(Guid eventId, Guid actorId, PapelUsuario actorRole, CancellationToken ct = default)
    {
        var ev = await _db.Eventos.AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventId, ct)
            ?? throw new NotFoundException("Evento não encontrado.");

        EventoService.EnsureOwnerOrAdmin(ev, actorId, actorRole);
        var now = _clock.UtcNow;
        EnsureEventAllowsQr(ev, now);
        var qr = await _db.QrCodesEvento
            .AsNoTracking()
            .FirstOrDefaultAsync(q => q.EventoId == eventId && q.Ativo && q.ExpiraEm > now, ct)
            ?? throw new NotFoundException("Nenhum QR Code ativo para este evento.");

        return MapQrDto(qr, ev.Titulo);
    }

    public async Task<EventQrCodeDto> GenerateEventQrCodeAsync(
        Guid eventId,
        Guid actorId,
        PapelUsuario actorRole,
        bool forceGenerate,
        CancellationToken ct = default)
    {
        var ev = await _db.Eventos.AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventId, ct)
            ?? throw new NotFoundException("Evento não encontrado.");

        EventoService.EnsureOwnerOrAdmin(ev, actorId, actorRole);
        var now = _clock.UtcNow;
        EnsureEventAllowsQr(ev, now);
        var activeQrs = await _db.QrCodesEvento
            .Where(q => q.EventoId == eventId && q.Ativo)
            .ToListAsync(ct);

        var currentValid = activeQrs.FirstOrDefault(q => q.ExpiraEm > now);
        if (currentValid is not null && !forceGenerate)
        {
            return MapQrDto(currentValid, ev.Titulo);
        }

        foreach (var old in activeQrs)
            old.Ativo = false;

        var created = new QrCodeEvento
        {
            Id = Guid.NewGuid(),
            EventoId = ev.Id,
            CriadoPorId = actorId,
            Token = _tokenService.GenerateOpaqueToken(24),
            Ativo = true,
            CriadoEm = now,
            ExpiraEm = now.AddHours(24)
        };

        _db.QrCodesEvento.Add(created);
        await _db.SaveChangesAsync(ct);
        return MapQrDto(created, ev.Titulo);
    }

    public async Task<IReadOnlyList<ParticipantAttendanceDto>> GetEventAttendanceAsync(
        Guid eventId,
        Guid actorId,
        PapelUsuario actorRole,
        CancellationToken ct = default)
    {
        var ev = await _db.Eventos.AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventId, ct)
            ?? throw new NotFoundException("Evento não encontrado.");

        EventoService.EnsureOwnerOrAdmin(ev, actorId, actorRole);

        var list = await _db.Inscricoes
            .AsNoTracking()
            .Include(i => i.Usuario)
            .Include(i => i.Certificado)
            .Where(i => i.EventoId == eventId && i.Status == StatusInscricao.Confirmado)
            .OrderBy(i => i.Usuario != null ? i.Usuario.Nome : string.Empty)
            .ToListAsync(ct);

        return list.Select(MapParticipantDto).ToList();
    }

    public async Task<ParticipantAttendanceDto> UpdateAttendanceAsync(
        Guid registrationId,
        Guid actorId,
        PapelUsuario actorRole,
        string rawStatus,
        CancellationToken ct = default)
    {
        if (!DomainMappings.TryParseStatusPresenca(rawStatus, out var status))
            throw new BusinessRuleException("Status de presença inválido.");

        try
        {
            return await _db.ExecuteAtomicAsync(async token =>
            {
                var eventId = await _db.Inscricoes.AsNoTracking()
                    .Where(i => i.Id == registrationId)
                    .Select(i => i.EventoId)
                    .FirstOrDefaultAsync(token);
                if (eventId == Guid.Empty) throw new NotFoundException("Registro de presença não encontrado.");
                await _db.LockEventForAttendanceAsync(eventId, token);

                var reg = await _db.Inscricoes
                    .Include(i => i.Evento)
                    .Include(i => i.Usuario)
                    .Include(i => i.Certificado)
                    .FirstOrDefaultAsync(i => i.Id == registrationId && i.Status == StatusInscricao.Confirmado, token)
                    ?? throw new NotFoundException("Registro de presença confirmado não encontrado.");

                var ev = reg.Evento ?? throw new NotFoundException("Evento associado não encontrado.");
                EventoService.EnsureOwnerOrAdmin(ev, actorId, actorRole);
                var now = _clock.UtcNow;
                if (status != StatusPresenca.Pendente)
                    EnsureEventHasEndedForAttendance(ev, now);
                if (status == StatusPresenca.Presente && ev.Status == StatusEvento.Cancelado)
                    throw new BusinessRuleException("Não é possível aprovar presença em um evento cancelado.");

                var previousStatus = reg.StatusPresenca;
                var previousCheckIn = reg.CheckInEm;
                if (status != StatusPresenca.Presente && reg.Certificado?.Status == StatusCertificado.Valido)
                    throw new ConflictException("A presença não pode ser alterada enquanto houver um certificado válido. Revogue o certificado antes da revisão.");
                if (status == StatusPresenca.Presente && reg.CheckInEm.HasValue && reg.CheckInEm.Value > now)
                    throw new BusinessRuleException("O horário do check-in é inválido.");

                reg.StatusPresenca = status;
                if (status == StatusPresenca.Presente)
                    reg.CheckInEm ??= now; // Presença manual docente gera seu próprio registro válido.
                // Ausente preserva o horário de um check-in QR rejeitado para auditoria.
                reg.AtualizadoEm = now;

                if (previousStatus != status || status == StatusPresenca.Presente && previousCheckIn is null)
                    await LogAttendanceDecisionAsync(actorId, status, reg, previousCheckIn, now, token);

                await _db.SaveChangesAsync(token);
                return MapParticipantDto(reg);
            }, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("A inscrição ou o evento foi alterado durante a decisão da presença. Atualize a lista e tente novamente.");
        }
    }

    public async Task BulkUpdateAttendanceAsync(
        BulkAttendanceRequestDto dto,
        Guid actorId,
        PapelUsuario actorRole,
        CancellationToken ct = default)
    {
        try
        {
            await _db.ExecuteAtomicAsync(async token =>
            {
                await _db.LockEventForAttendanceAsync(dto.EventId, token);
                var ev = await _db.Eventos.FirstOrDefaultAsync(e => e.Id == dto.EventId, token)
                    ?? throw new NotFoundException("Evento não encontrado.");
                EventoService.EnsureOwnerOrAdmin(ev, actorId, actorRole);

                var ids = dto.Attendances.Select(a => a.Id).Distinct().ToList();
                var regs = await _db.Inscricoes
                    .Include(i => i.Evento)
                    .Include(i => i.Certificado)
                    .Where(i => i.EventoId == dto.EventId && ids.Contains(i.Id) && i.Status == StatusInscricao.Confirmado)
                    .ToDictionaryAsync(i => i.Id, token);

                var now = _clock.UtcNow;
                foreach (var item in dto.Attendances)
                {
                    if (!regs.TryGetValue(item.Id, out var reg)) continue;
                    if (!DomainMappings.TryParseStatusPresenca(item.Status, out var nextStatus)) continue;
                    if (nextStatus != StatusPresenca.Pendente)
                        EnsureEventHasEndedForAttendance(ev, now);
                    if (nextStatus == StatusPresenca.Presente && ev.Status == StatusEvento.Cancelado)
                        throw new BusinessRuleException("Não é possível aprovar presença em um evento cancelado.");
                    if (nextStatus == StatusPresenca.Presente && reg.CheckInEm.HasValue && reg.CheckInEm.Value > now)
                        throw new BusinessRuleException("O horário do check-in é inválido.");

                    var previousStatus = reg.StatusPresenca;
                    var previousCheckIn = reg.CheckInEm;
                    if (nextStatus != StatusPresenca.Presente && reg.Certificado?.Status == StatusCertificado.Valido)
                        throw new ConflictException("A presença não pode ser alterada enquanto houver um certificado válido. Revogue o certificado antes da revisão.");
                    reg.StatusPresenca = nextStatus;
                    if (nextStatus == StatusPresenca.Presente)
                        reg.CheckInEm ??= now;
                    reg.AtualizadoEm = now;
                    if (previousStatus != nextStatus || nextStatus == StatusPresenca.Presente && previousCheckIn is null)
                        await LogAttendanceDecisionAsync(actorId, nextStatus, reg, previousCheckIn, now, token);
                }

                await _db.SaveChangesAsync(token);
                return true;
            }, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("Uma inscrição ou o evento foi alterado durante a decisão em lote. Atualize a lista e tente novamente.");
        }
    }

    public async Task<CheckInResultDto> CheckInWithQrCodeAsync(
        Guid actorId,
        QrCheckInRequestDto dto,
        CancellationToken ct = default)
    {
        var token = dto.Token.Trim();
        var eventId = await _db.QrCodesEvento.AsNoTracking()
            .Where(q => q.Token == token)
            .Select(q => q.EventoId)
            .FirstOrDefaultAsync(ct);
        if (eventId == Guid.Empty) throw new NotFoundException("QR Code inválido ou expirado.");

        try
        {
            return await _db.ExecuteAtomicAsync(async transactionCt =>
            {
                await _db.LockEventForAttendanceAsync(eventId, transactionCt);
                var now = _clock.UtcNow;
                var qr = await _db.QrCodesEvento
                    .Include(q => q.Evento)
                    .FirstOrDefaultAsync(q => q.Token == token && q.Ativo && q.ExpiraEm > now, transactionCt)
                    ?? throw new NotFoundException("QR Code inválido ou expirado.");
                var ev = qr.Evento ?? throw new NotFoundException("Evento associado ao QR Code não encontrado.");
                EnsureEventAllowsCheckIn(ev, now);

                var user = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == actorId, transactionCt)
                    ?? throw new UnauthorizedException("Usuário não autenticado.");
                if (!string.Equals(dto.Email.Trim(), user.Email, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(dto.Name.Trim(), user.Nome, StringComparison.OrdinalIgnoreCase))
                    throw new BusinessRuleException("Os dados informados devem corresponder aos da conta autenticada.");

                var reg = await _db.Inscricoes.FirstOrDefaultAsync(
                    i => i.UsuarioId == actorId && i.EventoId == qr.EventoId && i.Status == StatusInscricao.Confirmado,
                    transactionCt);
                if (reg is null)
                    throw new ForbiddenException("Você não possui inscrição confirmada neste evento.");

                var alreadyRegistered = reg.CheckInEm.HasValue;
                if (!alreadyRegistered)
                {
                    reg.StatusPresenca = StatusPresenca.Pendente;
                    reg.CheckInEm = now;
                    reg.AtualizadoEm = now;
                    await _db.SaveChangesAsync(transactionCt);
                }

                return new CheckInResultDto
                {
                    EventId = qr.EventoId.ToString(),
                    EventTitle = ev.Titulo,
                    Status = reg.StatusPresenca switch
                    {
                        StatusPresenca.Presente => "presente",
                        StatusPresenca.Ausente => "ausente",
                        _ => "aguardando_aprovacao"
                    },
                    CheckedInAt = reg.CheckInEm ?? now,
                    AlreadyRegistered = alreadyRegistered
                };
            }, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("A inscrição ou o evento foi alterado durante o check-in. Verifique a lista de presenças e tente novamente.");
        }
    }

    private static EventQrCodeDto MapQrDto(QrCodeEvento q, string eventTitle) => new()
    {
        EventId = q.EventoId.ToString(),
        EventTitle = eventTitle,
        Token = q.Token,
        GeneratedAt = q.CriadoEm,
        ExpiresAt = q.ExpiraEm,
        IsActive = q.Ativo
    };

    private static void EnsureEventHasEndedForAttendance(Evento evento, DateTimeOffset now)
    {
        if (evento.DataFim > now)
            throw new BusinessRuleException("A presença só pode ser aprovada ou rejeitada após o encerramento do evento.");
    }

    private static void EnsureEventAllowsQr(Evento evento, DateTimeOffset now)
    {
        if (evento.Status is StatusEvento.Cancelado or StatusEvento.Encerrado || now >= evento.DataFim)
            throw new BusinessRuleException("Não é possível disponibilizar QR Code para evento cancelado ou encerrado.");
    }

    private static void EnsureEventAllowsCheckIn(Evento evento, DateTimeOffset now)
    {
        if (evento.Status is StatusEvento.Cancelado or StatusEvento.Encerrado)
            throw new BusinessRuleException("O check-in não está disponível para este evento.");
        if (now < evento.DataInicio)
            throw new BusinessRuleException("O período de check-in deste evento ainda não começou.");
        if (now >= evento.DataFim)
            throw new BusinessRuleException("O período de check-in deste evento foi encerrado.");
    }

    private async Task LogAttendanceDecisionAsync(
        Guid actorId,
        StatusPresenca status,
        Inscricao registration,
        DateTimeOffset? previousCheckIn,
        DateTimeOffset now,
        CancellationToken ct)
    {
        if (_audit is null) return;
        var actor = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == actorId, ct);
        await _audit.LogAsync(
            actor,
            status == StatusPresenca.Presente ? "APROVAR_PRESENCA" : status == StatusPresenca.Ausente ? "REJEITAR_PRESENCA" : "REABRIR_PRESENCA",
            "Inscricao",
            registration.Id.ToString(),
            registration.Id.ToString(),
            new { eventoId = registration.EventoId, previousCheckIn, decidedAt = now },
            ct);
    }

    private static ParticipantAttendanceDto MapParticipantDto(Inscricao i) => new()
    {
        Id = i.Id.ToString(),
        Name = i.Usuario?.Nome ?? string.Empty,
        Email = i.Usuario?.Email ?? string.Empty,
        Matricula = i.Usuario?.Matricula ?? i.Usuario?.Siape ?? "---",
        Status = i.StatusPresenca.ToApiString(),
        RegistrationStatus = i.Status.ToApiString(),
        CheckInAt = i.CheckInEm,
        AvatarUrl = i.Usuario?.AvatarUrl,
        CertificateIssued = i.Certificado is not null && i.Certificado.Status == StatusCertificado.Valido
    };
}
