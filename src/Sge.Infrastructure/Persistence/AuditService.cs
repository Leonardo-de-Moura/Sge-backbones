using System.Text.Json;
using Sge.Application.Abstractions;
using Sge.Domain.Entities;

namespace Sge.Infrastructure.Persistence;

public sealed class AuditService : IAuditService
{
    private readonly SgeDbContext _db;
    private readonly ICurrentUserAccessor _currentUser;
    private readonly IDateTimeProvider _clock;

    public AuditService(SgeDbContext db, ICurrentUserAccessor currentUser, IDateTimeProvider clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public Task LogAsync(
        Usuario? actor,
        string action,
        string targetType,
        string? targetId,
        string targetLabel,
        object? details = null,
        CancellationToken ct = default)
    {
        var meta = _currentUser.GetMetadata();

        var entry = new AuditLog
        {
            Id = Guid.NewGuid(),
            AtorId = actor?.Id ?? _currentUser.UserId,
            AtorNome = actor?.Nome ?? "Sistema",
            AtorEmail = actor?.Email ?? _currentUser.Email ?? "sistema@sge-ifce.edu.br",
            Acao = action,
            TipoAlvo = targetType,
            AlvoId = targetId,
            RotuloAlvo = targetLabel,
            DetalhesJson = details is null ? null : JsonSerializer.Serialize(details),
            IpOrigem = meta.IpAddress,
            CorrelationId = meta.CorrelationId,
            CriadoEm = _clock.UtcNow
        };

        _db.AuditLogs.Add(entry);
        return Task.CompletedTask;
    }
}
