using Microsoft.EntityFrameworkCore;
using Sge.Application.Abstractions;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Domain.Common;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;

namespace Sge.Application.Services;

public sealed class AdminService
{
    private readonly ISgeDbContext _db;
    private readonly ITokenService _tokenService;
    private readonly IEmailService _emailService;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditService _audit;

    public AdminService(
        ISgeDbContext db,
        ITokenService tokenService,
        IEmailService emailService,
        IDateTimeProvider clock,
        IAuditService audit)
    {
        _db = db;
        _tokenService = tokenService;
        _emailService = emailService;
        _clock = clock;
        _audit = audit;
    }

    public async Task<AdminMetricsDto> GetMetricsAsync(CancellationToken ct = default)
    {
        var users = await _db.Usuarios.AsNoTracking().ToListAsync(ct);
        var events = await _db.Eventos.AsNoTracking().ToListAsync(ct);
        var registrations = await _db.Inscricoes.AsNoTracking()
            .Where(InscricaoRules.AtivaPredicate)
            .Select(i => new { i.Status, i.EventoId })
            .ToListAsync(ct);
        var operationalEventIds = events.Where(e => e.Status != StatusEvento.Cancelado).Select(e => e.Id).ToHashSet();
        var occupiedSlots = registrations.Count(r => InscricaoRules.ConsomeVaga(r.Status) && operationalEventIds.Contains(r.EventoId));
        var certs = await _db.Certificados.AsNoTracking().ToListAsync(ct);

        return new AdminMetricsDto
        {
            TotalUsers = users.Count,
            UsersByRole = new Dictionary<string, int>
            {
                ["Aluno"] = users.Count(u => u.Papel == PapelUsuario.Aluno),
                ["Professor"] = users.Count(u => u.Papel == PapelUsuario.Professor),
                ["Administrador"] = users.Count(u => u.Papel == PapelUsuario.Administrador)
            },
            ActiveUsers = users.Count(u => u.Ativo),
            InactiveUsers = users.Count(u => !u.Ativo),
            TotalEvents = events.Count,
            ActiveEvents = events.Count(e => e.Status == StatusEvento.Aberto),
            TotalRegistrations = registrations.Count,
            ConfirmedParticipants = registrations.Count(r => InscricaoRules.ConsomeVaga(r.Status)),
            PendingRegistrations = registrations.Count(r => r.Status == StatusInscricao.Pendente),
            OccupiedSlots = occupiedSlots,
            IssuedCertificates = certs.Count(c => c.Status == StatusCertificado.Valido),
            RevokedCertificates = certs.Count(c => c.Status == StatusCertificado.Revogado)
        };
    }

    public async Task<IReadOnlyList<EventCapacityDiscrepancyDto>> GetCapacityDiscrepanciesAsync(CancellationToken ct = default)
    {
        var rows = await _db.Eventos
            .AsNoTracking()
            .Select(ev => new
            {
                ev.Id,
                ev.Titulo,
                ev.Status,
                ev.TotalVagas,
                ev.VagasOcupadas,
                Calculated = _db.Inscricoes
                    .Where(InscricaoRules.ConsomeVagaPredicate)
                    .Count(i => i.EventoId == ev.Id)
            })
            .Where(row => row.VagasOcupadas != row.Calculated)
            .OrderBy(row => row.Titulo)
            .ToListAsync(ct);

        return rows.Select(row => new EventCapacityDiscrepancyDto
        {
            EventId = row.Id.ToString(),
            EventTitle = row.Titulo,
            EventStatus = row.Status.ToApiString(),
            TotalSlots = row.TotalVagas,
            StoredOccupiedSlots = row.VagasOcupadas,
            CalculatedOccupiedSlots = row.Calculated,
            Difference = row.VagasOcupadas - row.Calculated
        }).ToList();
    }

    public async Task<PaginatedResult<AdminUserSummaryDto>> GetUsersAsync(AdminUsersFilterQuery filter, CancellationToken ct = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 50);

        var q = _db.Usuarios.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim().ToLowerInvariant();
            q = q.Where(u =>
                u.Nome.ToLower().Contains(term) ||
                u.Email.ToLower().Contains(term) ||
                (u.Matricula != null && u.Matricula.ToLower().Contains(term)) ||
                (u.Siape != null && u.Siape.ToLower().Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(filter.Role) &&
            !string.Equals(filter.Role.Trim(), "Todos", StringComparison.OrdinalIgnoreCase) &&
            DomainMappings.TryParsePapel(filter.Role, out var parsedRole))
        {
            q = q.Where(u => u.Papel == parsedRole);
        }

        if (string.Equals(filter.Status?.Trim(), "Ativo", StringComparison.OrdinalIgnoreCase))
            q = q.Where(u => u.Ativo);
        else if (string.Equals(filter.Status?.Trim(), "Inativo", StringComparison.OrdinalIgnoreCase))
            q = q.Where(u => !u.Ativo);

        var total = await q.CountAsync(ct);
        var pageUsers = await q
            .OrderByDescending(u => u.CriadoEm)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var userIds = pageUsers.Select(u => u.Id).ToList();

        var regCounts = await _db.Inscricoes.AsNoTracking()
            .Where(i => userIds.Contains(i.UsuarioId) && i.Status != StatusInscricao.Cancelado)
            .GroupBy(i => i.UsuarioId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        var certCounts = await _db.Certificados.AsNoTracking()
            .Where(c => userIds.Contains(c.UsuarioId) && c.Status == StatusCertificado.Valido)
            .GroupBy(c => c.UsuarioId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        return new PaginatedResult<AdminUserSummaryDto>
        {
            Items = pageUsers.Select(u => MapUserSummary(
                u,
                regCounts.GetValueOrDefault(u.Id),
                certCounts.GetValueOrDefault(u.Id))).ToList(),
            Total = total,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<AdminUserSummaryDto> GetUserByIdAsync(Guid id, CancellationToken ct = default)
    {
        var user = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct)
            ?? throw new NotFoundException("Usuário não encontrado.");

        var regsCount = await _db.Inscricoes.CountAsync(i => i.UsuarioId == id && i.Status != StatusInscricao.Cancelado, ct);
        var certsCount = await _db.Certificados.CountAsync(c => c.UsuarioId == id && c.Status == StatusCertificado.Valido, ct);

        return MapUserSummary(user, regsCount, certsCount);
    }

    public async Task<AdminUserSummaryDto> UpdateUserRoleAsync(Guid adminId, Guid targetId, string rawRole, CancellationToken ct = default)
    {
        if (!DomainMappings.TryParsePapel(rawRole, out var nextRole))
            throw new BusinessRuleException("Papel inválido.");

        var admin = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == adminId, ct);
        var target = await _db.Usuarios.FirstOrDefaultAsync(u => u.Id == targetId, ct)
            ?? throw new NotFoundException("Usuário não encontrado.");

        if (target.AdministradorRaiz && (nextRole != PapelUsuario.Administrador || !target.Ativo))
        {
            await _audit.LogAsync(admin, "TENTATIVA_PROTEGIDA_ADMIN_RAIZ", "Usuario", target.Id.ToString(),
                target.Nome, new { operation = "ALTERAR_PAPEL", requestedRole = nextRole.ToApiString() }, ct);
            await _db.SaveChangesAsync(ct);
            throw new ForbiddenException("O administrador raiz é protegido e não pode ser rebaixado.");
        }

        if (target.Id == adminId && nextRole != PapelUsuario.Administrador)
            throw new ConflictException("Você não pode remover o próprio acesso de Administrador.");

        if (nextRole == PapelUsuario.Professor && string.IsNullOrWhiteSpace(target.Siape))
            throw new BusinessRuleException("Informe um SIAPE antes de atribuir o perfil de Professor.");

        if (target.Papel == PapelUsuario.Administrador && nextRole != PapelUsuario.Administrador)
        {
            var otherActiveAdmins = await _db.Usuarios.CountAsync(
                u => u.Id != target.Id && u.Papel == PapelUsuario.Administrador && u.Ativo, ct);
            if (otherActiveAdmins == 0)
                throw new ConflictException("Não é possível rebaixar o último Administrador ativo do sistema.");
        }

        var prevRole = target.Papel;
        target.Papel = nextRole;
        target.AtualizadoEm = _clock.UtcNow;

        await _audit.LogAsync(
            admin,
            "ALTERAR_PAPEL",
            "Usuario",
            target.Id.ToString(),
            $"{target.Nome} ({prevRole.ToApiString()} -> {nextRole.ToApiString()})",
            new { previousRole = prevRole.ToApiString(), newRole = nextRole.ToApiString() },
            ct);

        await _db.SaveChangesAsync(ct);
        return await GetUserByIdAsync(target.Id, ct);
    }

    public async Task<AdminUserSummaryDto> UpdateUserStatusAsync(Guid adminId, Guid targetId, bool isActive, CancellationToken ct = default)
    {
        var admin = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == adminId, ct);
        var target = await _db.Usuarios.FirstOrDefaultAsync(u => u.Id == targetId, ct)
            ?? throw new NotFoundException("Usuário não encontrado.");

        if (target.AdministradorRaiz && !isActive)
        {
            await _audit.LogAsync(admin, "TENTATIVA_PROTEGIDA_ADMIN_RAIZ", "Usuario", target.Id.ToString(),
                target.Nome, new { operation = "DESATIVAR_CONTA" }, ct);
            await _db.SaveChangesAsync(ct);
            throw new ForbiddenException("A conta do administrador raiz não pode ser desativada.");
        }

        if (target.Id == adminId && !isActive)
            throw new ConflictException("Você não pode desativar sua própria conta de Administrador.");

        if (!isActive && target.Papel == PapelUsuario.Administrador)
        {
            var otherActiveAdmins = await _db.Usuarios.CountAsync(
                u => u.Id != target.Id && u.Papel == PapelUsuario.Administrador && u.Ativo, ct);
            if (otherActiveAdmins == 0)
                throw new ConflictException("Não é possível desativar o último Administrador ativo do sistema.");
        }

        var now = _clock.UtcNow;
        target.Ativo = isActive;
        target.AtualizadoEm = now;

        if (!isActive)
        {
            var activeSessions = await _db.RefreshTokens
                .Where(r => r.UsuarioId == target.Id && r.RevogadoEm == null)
                .ToListAsync(ct);
            foreach (var rt in activeSessions)
                rt.RevogadoEm = now;
        }

        await _audit.LogAsync(
            admin,
            isActive ? "ATIVAR_CONTA" : "DESATIVAR_CONTA",
            "Usuario",
            target.Id.ToString(),
            target.Nome,
            new { isActive },
            ct);

        await _db.SaveChangesAsync(ct);
        return await GetUserByIdAsync(target.Id, ct);
    }

    public async Task<ConfirmationEmailResultDto> SendConfirmationEmailAsync(Guid adminId, Guid targetId, CancellationToken ct = default)
    {
        var admin = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == adminId, ct);
        var target = await _db.Usuarios.FirstOrDefaultAsync(u => u.Id == targetId, ct)
            ?? throw new NotFoundException("Usuário não encontrado.");

        if (target.EmailConfirmado)
            throw new ConflictException("Este usuário já confirmou o e-mail.");

        var now = _clock.UtcNow;
        var pendingTokens = await _db.TokensEmail
            .Where(t => t.UsuarioId == target.Id && t.Tipo == TipoTokenEmail.ConfirmacaoEmail && t.UsadoEm == null)
            .ToListAsync(ct);

        foreach (var old in pendingTokens)
            old.UsadoEm = now;

        var rawToken = _tokenService.GenerateOpaqueToken();
        _db.TokensEmail.Add(new TokenEmail
        {
            Id = Guid.NewGuid(),
            UsuarioId = target.Id,
            Tipo = TipoTokenEmail.ConfirmacaoEmail,
            TokenHash = _tokenService.HashToken(rawToken),
            ExpiraEm = now.AddHours(24),
            CriadoEm = now
        });

        await _audit.LogAsync(admin, "REENVIAR_CONFIRMACAO_EMAIL", "Usuario", target.Id.ToString(), target.Email, ct: ct);
        await _db.SaveChangesAsync(ct);

        await _emailService.SendEmailConfirmationAsync(target.Email, target.Nome, rawToken, ct);

        return new ConfirmationEmailResultDto
        {
            SentTo = target.Email,
            SentAt = now
        };
    }

    public async Task<IReadOnlyList<EventDto>> GetEventsAsync(string? search, string? status, CancellationToken ct = default)
    {
        var q = _db.Eventos
            .AsNoTracking()
            .Include(e => e.Organizador)
            .Include(e => e.Atividades.OrderBy(a => a.Ordem))
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            q = q.Where(e =>
                e.Titulo.ToLower().Contains(term) ||
                e.Local.ToLower().Contains(term) ||
                (e.Organizador != null && e.Organizador.Nome.ToLower().Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(status) &&
            !string.Equals(status.Trim(), "Todos", StringComparison.OrdinalIgnoreCase) &&
            DomainMappings.TryParseStatusEvento(status, out var parsedStatus))
        {
            q = q.Where(e => e.Status == parsedStatus);
        }

        var list = await q.OrderByDescending(e => e.CriadoEm).ToListAsync(ct);
        var occupiedByEvent = await GetOccupiedSlotsByEventAsync(list.Select(e => e.Id).ToList(), ct);
        return list.Select(ev => EventoService.MapEventDto(ev, occupiedByEvent.GetValueOrDefault(ev.Id))).ToList();
    }

    public async Task<EventDto> UpdateEventAsync(Guid adminId, Guid eventId, UpdateEventRequestDto dto, EventoService eventoService, CancellationToken ct = default)
    {
        var admin = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == adminId, ct);
        var updated = await eventoService.UpdateAsync(eventId, adminId, PapelUsuario.Administrador, dto, ct);

        await _audit.LogAsync(admin, "EDITAR_EVENTO", "Evento", updated.Id, updated.Title, ct: ct);
        await _db.SaveChangesAsync(ct);

        return updated;
    }

    public async Task<EventDto> CancelEventAsync(Guid adminId, Guid eventId, string? reason, CancellationToken ct = default)
    {
        var admin = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == adminId, ct);
        var ev = await _db.Eventos
            .Include(e => e.Organizador)
            .Include(e => e.Atividades)
            .FirstOrDefaultAsync(e => e.Id == eventId, ct)
            ?? throw new NotFoundException("Evento não encontrado.");

        ev.Status = StatusEvento.Cancelado;
        ev.MotivoCancelamento = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        ev.AtualizadoEm = _clock.UtcNow;

        await _audit.LogAsync(admin, "CANCELAR_EVENTO", "Evento", ev.Id.ToString(), ev.Titulo, new { reason = ev.MotivoCancelamento }, ct);
        await _db.SaveChangesAsync(ct);

        var occupied = await _db.Inscricoes
            .AsNoTracking()
            .Where(InscricaoRules.ConsomeVagaPredicate)
            .CountAsync(i => i.EventoId == ev.Id, ct);
        return EventoService.MapEventDto(ev, occupied);
    }

    public async Task DeleteEventAsync(Guid adminId, Guid eventId, CancellationToken ct = default)
    {
        var admin = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == adminId, ct);
        var ev = await _db.Eventos.FirstOrDefaultAsync(e => e.Id == eventId, ct)
            ?? throw new NotFoundException("Evento não encontrado.");

        var now = _clock.UtcNow;
        ev.ExcluidoEm = now;
        ev.AtualizadoEm = now;

        await _audit.LogAsync(admin, "EXCLUIR_EVENTO", "Evento", ev.Id.ToString(), ev.Titulo, ct: ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AdminCertificateItemDto>> GetCertificatesAsync(string? search, string? status, CancellationToken ct = default)
    {
        var q = _db.Certificados
            .AsNoTracking()
            .Include(c => c.Evento)
            .Include(c => c.Usuario)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            q = q.Where(c =>
                c.CodigoValidacao.ToLower().Contains(term) ||
                (c.Usuario != null && c.Usuario.Nome.ToLower().Contains(term)) ||
                (c.Evento != null && c.Evento.Titulo.ToLower().Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(status) &&
            !string.Equals(status.Trim(), "Todos", StringComparison.OrdinalIgnoreCase) &&
            DomainMappings.TryParseStatusCertificado(status, out var parsedStatus))
        {
            q = q.Where(c => c.Status == parsedStatus);
        }

        var list = await q.OrderByDescending(c => c.EmitidoEm).ToListAsync(ct);
        return list.Select(MapAdminCertDto).ToList();
    }

    public async Task<AdminCertificateItemDto> RevokeCertificateAsync(Guid adminId, Guid certId, string? reason, CancellationToken ct = default)
    {
        var admin = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == adminId, ct);
        var cert = await _db.Certificados
            .Include(c => c.Evento)
            .Include(c => c.Usuario)
            .FirstOrDefaultAsync(c => c.Id == certId, ct)
            ?? throw new NotFoundException("Certificado não encontrado.");

        var now = _clock.UtcNow;
        cert.Status = StatusCertificado.Revogado;
        cert.MotivoRevogacao = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        cert.RevogadoEm = now;
        cert.AtualizadoEm = now;

        await _audit.LogAsync(
            admin,
            "REVOGAR_CERTIFICADO",
            "Certificado",
            cert.Id.ToString(),
            $"{cert.CodigoValidacao} ({cert.Usuario?.Nome ?? "---"})",
            new { reason = cert.MotivoRevogacao },
            ct);

        await _db.SaveChangesAsync(ct);
        return MapAdminCertDto(cert);
    }

    public async Task<AdminCertificateItemDto> ReissueCertificateAsync(Guid adminId, Guid certId, CancellationToken ct = default)
    {
        return await _db.ExecuteAtomicAsync(async token =>
        {
            var admin = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == adminId, token);
            var cert = await _db.Certificados
                .Include(c => c.Evento)
                .Include(c => c.Usuario)
                .Include(c => c.Inscricao)
                .FirstOrDefaultAsync(c => c.Id == certId, token)
                ?? throw new NotFoundException("Certificado não encontrado.");

            var reg = cert.Inscricao
                ?? throw new ConflictException("A inscrição associada ao certificado não foi localizada.");
            var ev = cert.Evento
                ?? throw new ConflictException("O evento associado ao certificado não foi localizado.");
            var now = _clock.UtcNow;

            CertificateEligibility.EnsureCertificateMatchesRegistration(cert, reg);
            CertificateEligibility.EnsureEligible(reg, ev, now);

            cert.Status = StatusCertificado.Valido;
            cert.CodigoValidacao = _tokenService.GenerateValidationCode();
            cert.EmitidoEm = now;
            cert.EmitidoPorId = adminId;
            cert.RevogadoEm = null;
            cert.MotivoRevogacao = null;
            cert.AtualizadoEm = now;

            // Serialize reissue with cancellation and attendance changes via the same xmin row.
            reg.AtualizadoEm = now > reg.AtualizadoEm ? now : reg.AtualizadoEm.AddTicks(1);
            // Also serialize against cancellation of the event after eligibility is checked.
            ev.AtualizadoEm = now > ev.AtualizadoEm ? now : ev.AtualizadoEm.AddTicks(1);

            await _audit.LogAsync(
                admin,
                "REEMITIR_CERTIFICADO",
                "Certificado",
                cert.Id.ToString(),
                $"{cert.CodigoValidacao} ({cert.Usuario?.Nome ?? "---"})",
                ct: token);

            await _db.SaveChangesAsync(token);
            return MapAdminCertDto(cert);
        }, ct);
    }

    public async Task<IReadOnlyList<AuditLogEntryDto>> GetAuditLogsAsync(int limit = 50, CancellationToken ct = default)
    {
        var clamped = Math.Clamp(limit, 1, 100);
        var logs = await _db.AuditLogs
            .AsNoTracking()
            .OrderByDescending(l => l.CriadoEm)
            .Take(clamped)
            .ToListAsync(ct);

        return logs.Select(l => new AuditLogEntryDto
        {
            Id = l.Id.ToString(),
            ActorName = l.AtorNome,
            ActorEmail = l.AtorEmail,
            Action = l.Acao,
            TargetType = l.TipoAlvo,
            TargetLabel = l.RotuloAlvo,
            CreatedAt = l.CriadoEm
        }).ToList();
    }

    private static AdminUserSummaryDto MapUserSummary(Usuario u, int regsCount, int certsCount) => new()
    {
        Id = u.Id.ToString(),
        Name = u.Nome,
        Email = u.Email,
        Role = u.Papel.ToApiString(),
        Matricula = u.Matricula,
        Siape = u.Siape,
        IsRootAdministrator = u.AdministradorRaiz,
        AvatarUrl = u.AvatarUrl,
        IsActive = u.Ativo,
        EmailConfirmed = u.EmailConfirmado,
        CreatedAt = u.CriadoEm,
        RegistrationsCount = regsCount,
        CertificatesCount = certsCount
    };

    private static AdminCertificateItemDto MapAdminCertDto(Certificado c) => new()
    {
        Id = c.Id.ToString(),
        UserId = c.UsuarioId.ToString(),
        EventId = c.EventoId.ToString(),
        EventTitle = c.Evento?.Titulo ?? "Evento IFCE",
        IssueDate = c.EmitidoEm.ToString("dd/MM/yyyy"),
        Workload = c.CargaHoraria,
        ValidationCode = c.CodigoValidacao,
        ParticipantName = c.Usuario?.Nome ?? string.Empty,
        ParticipantEmail = c.Usuario?.Email ?? string.Empty,
        Status = c.Status.ToApiString()
    };

    private async Task<Dictionary<Guid, int>> GetOccupiedSlotsByEventAsync(
        IReadOnlyCollection<Guid> eventIds,
        CancellationToken ct)
    {
        if (eventIds.Count == 0)
            return new Dictionary<Guid, int>();

        return await _db.Inscricoes
            .AsNoTracking()
            .Where(InscricaoRules.ConsomeVagaPredicate)
            .Where(i => eventIds.Contains(i.EventoId))
            .GroupBy(i => i.EventoId)
            .Select(group => new { EventId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.EventId, item => item.Count, ct);
    }
}
