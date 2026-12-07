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

    public PresencaService(ISgeDbContext db, ITokenService tokenService, IDateTimeProvider clock)
    {
        _db = db;
        _tokenService = tokenService;
        _clock = clock;
    }

    public async Task<EventQrCodeDto> GetEventQrCodeAsync(Guid eventId, Guid actorId, PapelUsuario actorRole, CancellationToken ct = default)
    {
        var ev = await _db.Eventos.AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventId, ct)
            ?? throw new NotFoundException("Evento não encontrado.");

        EventoService.EnsureOwnerOrAdmin(ev, actorId, actorRole);

        var now = _clock.UtcNow;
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
            .Where(i => i.EventoId == eventId && i.Status != StatusInscricao.Cancelado)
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

        var reg = await _db.Inscricoes
            .Include(i => i.Evento)
            .Include(i => i.Usuario)
            .Include(i => i.Certificado)
            .FirstOrDefaultAsync(i => i.Id == registrationId && i.Status != StatusInscricao.Cancelado, ct)
            ?? throw new NotFoundException("Registro de presença não encontrado.");

        if (reg.Evento is null)
            throw new NotFoundException("Evento associado não encontrado.");

        EventoService.EnsureOwnerOrAdmin(reg.Evento, actorId, actorRole);

        var now = _clock.UtcNow;
        reg.StatusPresenca = status;
        reg.CheckInEm = status == StatusPresenca.Presente ? (reg.CheckInEm ?? now) : null;
        reg.AtualizadoEm = now;

        await _db.SaveChangesAsync(ct);
        return MapParticipantDto(reg);
    }

    public async Task BulkUpdateAttendanceAsync(
        BulkAttendanceRequestDto dto,
        Guid actorId,
        PapelUsuario actorRole,
        CancellationToken ct = default)
    {
        var ev = await _db.Eventos.AsNoTracking().FirstOrDefaultAsync(e => e.Id == dto.EventId, ct)
            ?? throw new NotFoundException("Evento não encontrado.");

        EventoService.EnsureOwnerOrAdmin(ev, actorId, actorRole);

        var ids = dto.Attendances.Select(a => a.Id).Distinct().ToList();
        var regs = await _db.Inscricoes
            .Where(i => i.EventoId == dto.EventId && ids.Contains(i.Id) && i.Status != StatusInscricao.Cancelado)
            .ToDictionaryAsync(i => i.Id, ct);

        var now = _clock.UtcNow;
        foreach (var item in dto.Attendances)
        {
            if (!regs.TryGetValue(item.Id, out var reg)) continue;
            if (!DomainMappings.TryParseStatusPresenca(item.Status, out var nextStatus)) continue;

            reg.StatusPresenca = nextStatus;
            reg.CheckInEm = nextStatus == StatusPresenca.Presente ? (reg.CheckInEm ?? now) : null;
            reg.AtualizadoEm = now;
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<CheckInResultDto> CheckInWithQrCodeAsync(
        Guid actorId,
        QrCheckInRequestDto dto,
        CancellationToken ct = default)
    {
        var now = _clock.UtcNow;
        var token = dto.Token.Trim();

        var qr = await _db.QrCodesEvento
            .AsNoTracking()
            .Include(q => q.Evento)
            .FirstOrDefaultAsync(q => q.Token == token && q.Ativo && q.ExpiraEm > now, ct)
            ?? throw new NotFoundException("QR Code inválido ou expirado.");

        var user = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == actorId, ct)
            ?? throw new UnauthorizedException("Usuário não autenticado.");

        if (!string.Equals(dto.Email.Trim(), user.Email, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(dto.Name.Trim(), user.Nome, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException("Os dados informados devem corresponder aos da conta autenticada.");
        }

        var reg = await _db.Inscricoes
            .FirstOrDefaultAsync(i => i.UsuarioId == actorId && i.EventoId == qr.EventoId && i.Status == StatusInscricao.Confirmado, ct);

        if (reg is null)
            throw new ForbiddenException("Você não possui inscrição confirmada neste evento.");

        var alreadyRegistered = reg.StatusPresenca == StatusPresenca.Presente;
        if (!alreadyRegistered)
        {
            reg.StatusPresenca = StatusPresenca.Presente;
            reg.CheckInEm = now;
            reg.AtualizadoEm = now;
            await _db.SaveChangesAsync(ct);
        }

        return new CheckInResultDto
        {
            EventId = qr.EventoId.ToString(),
            EventTitle = qr.Evento?.Titulo ?? "Evento IFCE",
            Status = "presente",
            CheckedInAt = reg.CheckInEm ?? now,
            AlreadyRegistered = alreadyRegistered
        };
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

    private static ParticipantAttendanceDto MapParticipantDto(Inscricao i) => new()
    {
        Id = i.Id.ToString(),
        Name = i.Usuario?.Nome ?? string.Empty,
        Email = i.Usuario?.Email ?? string.Empty,
        Matricula = i.Usuario?.Matricula ?? i.Usuario?.Siape ?? "---",
        Status = i.StatusPresenca.ToApiString(),
        RegistrationStatus = i.Status.ToApiString(),
        AvatarUrl = i.Usuario?.AvatarUrl,
        CertificateIssued = i.Certificado is not null && i.Certificado.Status == StatusCertificado.Valido
    };
}
