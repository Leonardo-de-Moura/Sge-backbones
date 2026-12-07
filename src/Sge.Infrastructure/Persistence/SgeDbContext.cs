using Microsoft.EntityFrameworkCore;
using Sge.Application.Abstractions;
using Sge.Domain.Entities;

namespace Sge.Infrastructure.Persistence;

public sealed class SgeDbContext : DbContext, ISgeDbContext
{
    public SgeDbContext(DbContextOptions<SgeDbContext> options) : base(options)
    {
    }

    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Evento> Eventos => Set<Evento>();
    public DbSet<AtividadeEvento> AtividadesEvento => Set<AtividadeEvento>();
    public DbSet<Inscricao> Inscricoes => Set<Inscricao>();
    public DbSet<QrCodeEvento> QrCodesEvento => Set<QrCodeEvento>();
    public DbSet<Certificado> Certificados => Set<Certificado>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<TokenEmail> TokensEmail => Set<TokenEmail>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public async Task<T> ExecuteAtomicAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default)
    {
        if (!Database.IsRelational())
        {
            try
            {
                return await action(cancellationToken);
            }
            catch
            {
                ChangeTracker.Clear();
                throw;
            }
        }

        await using var tx = await Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await action(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            ChangeTracker.Clear();
            throw;
        }
    }

    public void ClearChangeTracker() => ChangeTracker.Clear();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SgeDbContext).Assembly);
        if (!Database.IsNpgsql())
        {
            modelBuilder.Entity<Evento>().Property(x => x.RowVersion).ValueGeneratedNever();
            modelBuilder.Entity<Inscricao>().Property(x => x.RowVersion).ValueGeneratedNever();
        }
    }
}
