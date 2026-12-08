using Microsoft.EntityFrameworkCore;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Domain.Entities;
using Sge.Domain.Enums;

namespace Sge.Application.Abstractions;

public interface ISgeDbContext
{
    DbSet<Usuario> Usuarios { get; }
    DbSet<Evento> Eventos { get; }
    DbSet<AtividadeEvento> AtividadesEvento { get; }
    DbSet<Inscricao> Inscricoes { get; }
    DbSet<QrCodeEvento> QrCodesEvento { get; }
    DbSet<Certificado> Certificados { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<TokenEmail> TokensEmail { get; }
    DbSet<AuditLog> AuditLogs { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task<T> ExecuteAtomicAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default);
    Task LockEventForAttendanceAsync(Guid eventId, CancellationToken cancellationToken = default);
    void ClearChangeTracker();
}

public interface IUniqueConstraintViolationDetector
{
    bool IsViolation(Exception exception, string constraintName);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string passwordHash);
}

public interface ITokenService
{
    (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(Usuario usuario);
    string GenerateOpaqueToken(int byteCount = 32);
    string HashToken(string rawToken);
    string GenerateValidationCode();
    string GenerateTicketCode();
}

public interface IEmailService
{
    Task SendEmailConfirmationAsync(string toEmail, string recipientName, string rawToken, CancellationToken ct = default);
    Task SendPasswordResetAsync(string toEmail, string recipientName, string rawToken, CancellationToken ct = default);
    Task SendEventUpdateAsync(string toEmail, string recipientName, EventUpdateEmailDto message, CancellationToken ct = default);
}

public interface ICertificatePdfGenerator
{
    byte[] Generate(string participantName, string eventTitle, string workload, string issueDate, string validationCode);
}

public interface IPerformanceReportExporter
{
    byte[] GenerateXlsx(PerformanceDashboardDto dashboard, string title);
    byte[] GenerateCsv(PerformanceDashboardDto dashboard);
}

public interface IDateTimeProvider
{
    DateTimeOffset UtcNow { get; }
}

public interface ICurrentUserAccessor
{
    Guid? UserId { get; }
    string? Email { get; }
    PapelUsuario? Role { get; }
    bool IsAuthenticated { get; }
    RequestMetadata GetMetadata();
}

public interface IAuditService
{
    Task LogAsync(
        Usuario? actor,
        string action,
        string targetType,
        string? targetId,
        string targetLabel,
        object? details = null,
        CancellationToken ct = default);
}
