using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Sge.Application.Abstractions;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Domain.Common;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;

namespace Sge.Application.Services;

public sealed class AuthService
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);

    private readonly ISgeDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly IEmailService _emailService;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditService _audit;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        ISgeDbContext db,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        IEmailService emailService,
        IDateTimeProvider clock,
        IAuditService audit,
        ILogger<AuthService> logger)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _emailService = emailService;
        _clock = clock;
        _audit = audit;
        _logger = logger;
    }

    public async Task<UserDto> RegisterStudentAsync(
        RegisterStudentRequestDto dto,
        CancellationToken ct = default,
        bool autoConfirmEmail = false)
    {
        var email = dto.Email.Trim().ToLowerInvariant();
        var matricula = string.IsNullOrWhiteSpace(dto.Matricula) ? null : dto.Matricula.Trim();

        if (await _db.Usuarios.AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("Já existe uma conta cadastrada com este e-mail.");

        if (matricula is not null && await _db.Usuarios.AnyAsync(u => u.Matricula == matricula, ct))
            throw new ConflictException("Já existe uma conta cadastrada com esta matrícula.");

        var now = _clock.UtcNow;
        var user = new Usuario
        {
            Id = Guid.NewGuid(),
            Nome = dto.Name.Trim(),
            Email = email,
            SenhaHash = _passwordHasher.Hash(dto.Password),
            Papel = PapelUsuario.Aluno,
            Matricula = matricula,
            EmailConfirmado = autoConfirmEmail,
            Ativo = true,
            CriadoEm = now,
            AtualizadoEm = now
        };

        _db.Usuarios.Add(user);
        if (!autoConfirmEmail)
        {
            var rawToken = _tokenService.GenerateOpaqueToken();
            _db.TokensEmail.Add(new TokenEmail
            {
                Id = Guid.NewGuid(),
                UsuarioId = user.Id,
                Tipo = TipoTokenEmail.ConfirmacaoEmail,
                TokenHash = _tokenService.HashToken(rawToken),
                ExpiraEm = now.AddHours(24),
                CriadoEm = now
            });

            await _db.SaveChangesAsync(ct);
            await SendEmailBestEffortAsync(
                () => _emailService.SendEmailConfirmationAsync(user.Email, user.Nome, rawToken, ct),
                user.Email);
        }
        else
        {
            await _db.SaveChangesAsync(ct);
        }

        return MapUserDto(user);
    }

    public async Task<UserDto> RegisterTeacherAsync(
        RegisterTeacherRequestDto dto,
        CancellationToken ct = default,
        bool autoConfirmEmail = false)
    {
        var email = dto.Email.Trim().ToLowerInvariant();
        var siape = dto.Siape.Trim();

        if (await _db.Usuarios.AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("Já existe uma conta cadastrada com este e-mail.");

        if (await _db.Usuarios.AnyAsync(u => u.Siape == siape, ct))
            throw new ConflictException("Já existe uma conta cadastrada com este número SIAPE.");

        var now = _clock.UtcNow;
        var user = new Usuario
        {
            Id = Guid.NewGuid(),
            Nome = dto.Name.Trim(),
            Email = email,
            SenhaHash = _passwordHasher.Hash(dto.Password),
            Papel = PapelUsuario.Professor,
            Siape = siape,
            EmailConfirmado = autoConfirmEmail,
            Ativo = true,
            CriadoEm = now,
            AtualizadoEm = now
        };

        _db.Usuarios.Add(user);
        if (!autoConfirmEmail)
        {
            var rawToken = _tokenService.GenerateOpaqueToken();
            _db.TokensEmail.Add(new TokenEmail
            {
                Id = Guid.NewGuid(),
                UsuarioId = user.Id,
                Tipo = TipoTokenEmail.ConfirmacaoEmail,
                TokenHash = _tokenService.HashToken(rawToken),
                ExpiraEm = now.AddHours(24),
                CriadoEm = now
            });

            await _db.SaveChangesAsync(ct);
            await SendEmailBestEffortAsync(
                () => _emailService.SendEmailConfirmationAsync(user.Email, user.Nome, rawToken, ct),
                user.Email);
        }
        else
        {
            await _db.SaveChangesAsync(ct);
        }

        return MapUserDto(user);
    }

    public async Task<EmailConfirmationResultDto> ConfirmEmailAsync(string rawToken, CancellationToken ct = default)
    {
        var hash = _tokenService.HashToken(rawToken.Trim());
        var now = _clock.UtcNow;

        var token = await _db.TokensEmail
            .Include(t => t.Usuario)
            .FirstOrDefaultAsync(t => t.TokenHash == hash && t.Tipo == TipoTokenEmail.ConfirmacaoEmail, ct);

        if (token is null || token.Usuario is null)
            throw new NotFoundException("Token de confirmação inválido.");

        if (!token.EstaValido(now))
            throw new BusinessRuleException("Este link de confirmação já foi utilizado ou expirou.");

        token.UsadoEm = now;
        token.Usuario.EmailConfirmado = true;
        token.Usuario.AtualizadoEm = now;
        await _db.SaveChangesAsync(ct);

        return new EmailConfirmationResultDto
        {
            Email = token.Usuario.Email,
            Role = token.Usuario.Papel.ToApiString()
        };
    }

    public async Task RequestConfirmationEmailAsync(string rawEmail, CancellationToken ct = default)
    {
        var email = rawEmail.Trim().ToLowerInvariant();
        var user = await _db.Usuarios.FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user is null || !user.Ativo || user.EmailConfirmado)
            return;

        var now = _clock.UtcNow;
        var pendingTokens = await _db.TokensEmail
            .Where(t => t.UsuarioId == user.Id && t.Tipo == TipoTokenEmail.ConfirmacaoEmail && t.UsadoEm == null)
            .ToListAsync(ct);

        foreach (var old in pendingTokens)
            old.UsadoEm = now;

        var rawToken = _tokenService.GenerateOpaqueToken();
        _db.TokensEmail.Add(new TokenEmail
        {
            Id = Guid.NewGuid(),
            UsuarioId = user.Id,
            Tipo = TipoTokenEmail.ConfirmacaoEmail,
            TokenHash = _tokenService.HashToken(rawToken),
            ExpiraEm = now.AddHours(24),
            CriadoEm = now
        });

        await _db.SaveChangesAsync(ct);

        await SendEmailBestEffortAsync(
            () => _emailService.SendEmailConfirmationAsync(user.Email, user.Nome, rawToken, ct),
            user.Email);
    }

    public async Task<AuthSessionDto> LoginAsync(LoginRequestDto dto, RequestMetadata meta, CancellationToken ct = default)
    {
        var email = dto.Email.Trim().ToLowerInvariant();
        var now = _clock.UtcNow;

        var user = await _db.Usuarios.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
            throw new UnauthorizedException("E-mail ou senha incorretos.");

        if (user.BloqueadoAte.HasValue && user.BloqueadoAte.Value > now)
            throw new AccountLockedException("Conta temporariamente bloqueada devido a múltiplas tentativas falhas. Tente novamente mais tarde.");

        if (!_passwordHasher.Verify(dto.Password, user.SenhaHash))
        {
            user.TentativasFalhas += 1;
            if (user.TentativasFalhas >= MaxFailedAttempts)
            {
                user.BloqueadoAte = now.Add(LockoutDuration);
            }
            user.AtualizadoEm = now;
            await _db.SaveChangesAsync(ct);
            throw new UnauthorizedException("E-mail ou senha incorretos.");
        }

        if (!user.Ativo)
            throw new ForbiddenException("Esta conta foi desativada pelo administrador.");

        if (!user.EmailConfirmado)
            throw new ForbiddenException("Confirme seu e-mail institucional antes de acessar o sistema.");

        if (!string.IsNullOrWhiteSpace(dto.PortalRole) &&
            (!DomainMappings.TryParsePapel(dto.PortalRole, out var portalRole) || portalRole != user.Papel))
        {
            throw new ForbiddenException("Esta conta não possui acesso ao portal selecionado.");
        }

        user.TentativasFalhas = 0;
        user.BloqueadoAte = null;
        user.AtualizadoEm = now;

        var session = IssueSession(user, Guid.NewGuid(), meta, now);
        await _db.SaveChangesAsync(ct);

        return session;
    }

    public async Task<AuthSessionDto> RefreshAsync(string? rawRefreshToken, RequestMetadata meta, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
            throw new UnauthorizedException("Sessão não encontrada.");

        var hash = _tokenService.HashToken(rawRefreshToken.Trim());
        var now = _clock.UtcNow;

        var stored = await _db.RefreshTokens
            .Include(r => r.Usuario)
            .FirstOrDefaultAsync(r => r.TokenHash == hash, ct);

        if (stored is null)
            throw new UnauthorizedException("Sessão inválida ou expirada.");

        // Detecção de reuso: token já revogado/rotacionado foi reapresentado
        if (stored.RevogadoEm.HasValue)
        {
            var familyTokens = await _db.RefreshTokens
                .Where(r => r.FamiliaId == stored.FamiliaId && r.RevogadoEm == null)
                .ToListAsync(ct);

            foreach (var item in familyTokens)
                item.RevogadoEm = now;

            await _audit.LogAsync(stored.Usuario, "REUSO_REFRESH_TOKEN", "Sessao", stored.UsuarioId.ToString(),
                $"Família de refresh tokens revogada por reuso ({stored.Usuario?.Email ?? stored.UsuarioId.ToString()})", ct: ct);

            await _db.SaveChangesAsync(ct);
            throw new UnauthorizedException("Sessão revogada por segurança. Faça login novamente.");
        }

        if (stored.ExpiraEm <= now)
            throw new UnauthorizedException("Sessão expirada.");

        if (stored.Usuario is null || !stored.Usuario.Ativo || stored.Usuario.ExcluidoEm is not null)
            throw new UnauthorizedException("Conta inválida ou desativada.");

        var nextSession = IssueSession(stored.Usuario, stored.FamiliaId, meta, now);
        stored.RevogadoEm = now;
        stored.SubstituidoPorHash = _tokenService.HashToken(nextSession.RawRefreshToken);

        await _db.SaveChangesAsync(ct);
        return nextSession;
    }

    public async Task LogoutAsync(string? rawRefreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken)) return;

        var hash = _tokenService.HashToken(rawRefreshToken.Trim());
        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(r => r.TokenHash == hash, ct);
        if (stored is not null && stored.RevogadoEm is null)
        {
            stored.RevogadoEm = _clock.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
    }

    public async Task ForgotPasswordAsync(string rawEmail, CancellationToken ct = default)
    {
        var email = rawEmail.Trim().ToLowerInvariant();
        var user = await _db.Usuarios.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null || !user.Ativo) return;

        var now = _clock.UtcNow;
        var pending = await _db.TokensEmail
            .Where(t => t.UsuarioId == user.Id && t.Tipo == TipoTokenEmail.RedefinicaoSenha && t.UsadoEm == null)
            .ToListAsync(ct);

        foreach (var old in pending)
            old.UsadoEm = now;

        var rawToken = _tokenService.GenerateOpaqueToken();
        _db.TokensEmail.Add(new TokenEmail
        {
            Id = Guid.NewGuid(),
            UsuarioId = user.Id,
            Tipo = TipoTokenEmail.RedefinicaoSenha,
            TokenHash = _tokenService.HashToken(rawToken),
            ExpiraEm = now.AddMinutes(30),
            CriadoEm = now
        });

        await _db.SaveChangesAsync(ct);

        await SendEmailBestEffortAsync(
            () => _emailService.SendPasswordResetAsync(user.Email, user.Nome, rawToken, ct),
            user.Email);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequestDto dto, CancellationToken ct = default)
    {
        var hash = _tokenService.HashToken(dto.Token.Trim());
        var now = _clock.UtcNow;

        var token = await _db.TokensEmail
            .Include(t => t.Usuario)
            .FirstOrDefaultAsync(t => t.TokenHash == hash && t.Tipo == TipoTokenEmail.RedefinicaoSenha, ct);

        if (token is null || token.Usuario is null)
            throw new NotFoundException("Token de redefinição inválido.");

        if (!token.EstaValido(now))
            throw new BusinessRuleException("Este link de redefinição expirou ou já foi utilizado.");

        token.UsadoEm = now;
        token.Usuario.SenhaHash = _passwordHasher.Hash(dto.NewPassword);
        token.Usuario.EmailConfirmado = true;
        token.Usuario.TentativasFalhas = 0;
        token.Usuario.BloqueadoAte = null;
        token.Usuario.AtualizadoEm = now;

        var pendingConfirmationTokens = await _db.TokensEmail
            .Where(t => t.UsuarioId == token.UsuarioId &&
                        t.Tipo == TipoTokenEmail.ConfirmacaoEmail &&
                        t.UsadoEm == null)
            .ToListAsync(ct);

        foreach (var confirmationToken in pendingConfirmationTokens)
            confirmationToken.UsadoEm = now;

        var activeRefreshTokens = await _db.RefreshTokens
            .Where(r => r.UsuarioId == token.UsuarioId && r.RevogadoEm == null)
            .ToListAsync(ct);

        foreach (var rt in activeRefreshTokens)
            rt.RevogadoEm = now;

        await _db.SaveChangesAsync(ct);
    }

    public async Task<UserDto> GetProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            throw new UnauthorizedException("Usuário não encontrado.");

        return MapUserDto(user);
    }

    private AuthSessionDto IssueSession(Usuario user, Guid familyId, RequestMetadata meta, DateTimeOffset now)
    {
        var (accessToken, expiresAt) = _tokenService.GenerateAccessToken(user);
        var rawRefresh = _tokenService.GenerateOpaqueToken(32);
        var refreshExpiresAt = now.Add(RefreshTokenLifetime);

        _db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UsuarioId = user.Id,
            FamiliaId = familyId,
            TokenHash = _tokenService.HashToken(rawRefresh),
            IpCriacao = meta.IpAddress,
            UserAgent = meta.UserAgent?.Length > 300 ? meta.UserAgent[..300] : meta.UserAgent,
            ExpiraEm = refreshExpiresAt,
            CriadoEm = now
        });

        return new AuthSessionDto
        {
            Token = accessToken,
            ExpiresAt = expiresAt,
            User = MapUserDto(user),
            RawRefreshToken = rawRefresh,
            RefreshTokenExpiresAt = refreshExpiresAt
        };
    }

    private async Task SendEmailBestEffortAsync(Func<Task> sendAction, string email)
    {
        try
        {
            await sendAction();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao enviar e-mail transacional para {Email}.", email);
        }
    }

    public static UserDto MapUserDto(Usuario u) => new()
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
        CreatedAt = u.CriadoEm
    };
}

public sealed class PerfilService
{
    private readonly ISgeDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IDateTimeProvider _clock;

    public PerfilService(ISgeDbContext db, IPasswordHasher passwordHasher, IDateTimeProvider clock)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _clock = clock;
    }

    public async Task<UserDto> GetMyProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Usuário não encontrado.");
        return AuthService.MapUserDto(user);
    }

    public async Task<UserDto> UpdateMyProfileAsync(Guid userId, UpdateProfileRequestDto dto, CancellationToken ct = default)
    {
        var user = await _db.Usuarios.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Usuário não encontrado.");

        var nextMatricula = string.IsNullOrWhiteSpace(dto.Matricula) ? null : dto.Matricula.Trim();
        var nextSiape = string.IsNullOrWhiteSpace(dto.Siape) ? null : dto.Siape.Trim();

        if (nextMatricula is not null && nextMatricula != user.Matricula)
        {
            if (await _db.Usuarios.AnyAsync(u => u.Id != userId && u.Matricula == nextMatricula, ct))
                throw new ConflictException("Esta matrícula já está vinculada a outro usuário.");
            user.Matricula = nextMatricula;
        }

        if (nextSiape is not null && nextSiape != user.Siape)
        {
            if (await _db.Usuarios.AnyAsync(u => u.Id != userId && u.Siape == nextSiape, ct))
                throw new ConflictException("Este registro SIAPE já está vinculado a outro usuário.");
            user.Siape = nextSiape;
        }

        user.Nome = dto.Name.Trim();
        if (dto.AvatarUrl is not null)
        {
            user.AvatarUrl = string.IsNullOrWhiteSpace(dto.AvatarUrl) ? null : dto.AvatarUrl.Trim();
        }
        user.AtualizadoEm = _clock.UtcNow;

        await _db.SaveChangesAsync(ct);
        return AuthService.MapUserDto(user);
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequestDto dto, CancellationToken ct = default)
    {
        var user = await _db.Usuarios.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Usuário não encontrado.");

        if (!_passwordHasher.Verify(dto.CurrentPassword, user.SenhaHash))
            throw new UnauthorizedException("A senha atual informada está incorreta.");

        var now = _clock.UtcNow;
        user.SenhaHash = _passwordHasher.Hash(dto.NewPassword);
        user.AtualizadoEm = now;

        await _db.SaveChangesAsync(ct);
    }
}
