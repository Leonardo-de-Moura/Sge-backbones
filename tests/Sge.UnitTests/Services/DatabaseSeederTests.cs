using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Sge.Application.Abstractions;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Infrastructure.Persistence;
using Sge.Infrastructure.Persistence.Seed;
using Xunit;

namespace Sge.UnitTests.Services;

public sealed class DatabaseSeederTests
{
    private sealed class FixedClock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    }

    private static SgeDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<SgeDbContext>()
            .UseInMemoryDatabase($"sge-seeder-{Guid.NewGuid()}")
            .Options;
        return new SgeDbContext(options);
    }

    private static Usuario MakeUser(
        string email,
        PapelUsuario role = PapelUsuario.Administrador,
        bool active = true,
        DateTimeOffset? deletedAt = null,
        bool isRoot = false) => new()
    {
        Id = Guid.NewGuid(),
        Nome = "Administrador de teste",
        Email = email,
        SenhaHash = "hash",
        Papel = role,
        Ativo = active,
        EmailConfirmado = true,
        AdministradorRaiz = isRoot,
        ExcluidoEm = deletedAt,
        CriadoEm = DateTimeOffset.UtcNow,
        AtualizadoEm = DateTimeOffset.UtcNow
    };

    private static DatabaseSeeder CreateSeeder(SgeDbContext db, string? configuredEmail)
    {
        var config = new Mock<IConfiguration>();
        if (configuredEmail is not null)
            config.Setup(x => x["SEED_ADMIN_EMAIL"]).Returns(configuredEmail);

        return new DatabaseSeeder(
            db,
            Mock.Of<IPasswordHasher>(),
            new FixedClock(),
            config.Object,
            NullLogger<DatabaseSeeder>.Instance);
    }

    [Fact]
    public async Task SeedAsync_MarksTheSingleActiveAdministratorConfiguredByEmail()
    {
        await using var db = CreateDb();
        var account = MakeUser("root@example.org");
        db.Usuarios.Add(account);
        await db.SaveChangesAsync();

        await CreateSeeder(db, "root@example.org").SeedAsync(isDevelopment: false);

        Assert.True(account.AdministradorRaiz);
        Assert.Single(await db.Usuarios.IgnoreQueryFilters().Where(u => u.AdministradorRaiz).ToListAsync());
    }

    [Fact]
    public async Task SeedAsync_NormalizesWhitespaceAndCaseInConfiguredEmail()
    {
        await using var db = CreateDb();
        var account = MakeUser("root@example.org");
        db.Usuarios.Add(account);
        await db.SaveChangesAsync();

        await CreateSeeder(db, "  ROOT@Example.Org  ").SeedAsync(isDevelopment: false);

        Assert.True(account.AdministradorRaiz);
    }

    [Fact]
    public async Task SeedAsync_RejectsAnInactiveConfiguredAccountWithoutGrantingRoot()
    {
        await using var db = CreateDb();
        var account = MakeUser("root@example.org", active: false);
        db.Usuarios.Add(account);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeeder(db, account.Email).SeedAsync(isDevelopment: false));

        Assert.False(account.AdministradorRaiz);
    }

    [Fact]
    public async Task SeedAsync_RejectsASoftDeletedConfiguredAccountWithoutGrantingRoot()
    {
        await using var db = CreateDb();
        var account = MakeUser("root@example.org", deletedAt: DateTimeOffset.UtcNow);
        db.Usuarios.Add(account);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeeder(db, account.Email).SeedAsync(isDevelopment: false));

        Assert.False(account.AdministradorRaiz);
    }

    [Fact]
    public async Task SeedAsync_RejectsMissingEmailWithoutCreatingAnAdministrator()
    {
        await using var db = CreateDb();
        var existingAdmin = MakeUser("other-admin@example.org");
        db.Usuarios.Add(existingAdmin);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeeder(db, "missing@example.org").SeedAsync(isDevelopment: false));

        Assert.False(existingAdmin.AdministradorRaiz);
        Assert.Single(await db.Usuarios.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task SeedAsync_RejectsConfiguredAccountWithNonAdministratorRole()
    {
        await using var db = CreateDb();
        var account = MakeUser("root@example.org", role: PapelUsuario.Professor);
        db.Usuarios.Add(account);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeeder(db, account.Email).SeedAsync(isDevelopment: false));

        Assert.False(account.AdministradorRaiz);
    }

    [Fact]
    public async Task SeedAsync_RejectsEquivalentEmailDuplicatesIncludingSoftDeletedRows()
    {
        await using var db = CreateDb();
        var active = MakeUser("root@example.org");
        var deletedVariant = MakeUser("ROOT@EXAMPLE.ORG", deletedAt: DateTimeOffset.UtcNow);
        db.Usuarios.AddRange(active, deletedVariant);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeeder(db, "root@example.org").SeedAsync(isDevelopment: false));

        Assert.False(active.AdministradorRaiz);
        Assert.False(deletedVariant.AdministradorRaiz);
    }

    [Fact]
    public async Task SeedAsync_PreservesAnExistingValidRootForTheConfiguredAccount()
    {
        await using var db = CreateDb();
        var root = MakeUser("root@example.org", isRoot: true);
        var originalUpdatedAt = root.AtualizadoEm;
        db.Usuarios.Add(root);
        await db.SaveChangesAsync();

        await CreateSeeder(db, root.Email).SeedAsync(isDevelopment: false);

        Assert.True(root.AdministradorRaiz);
        Assert.Equal(originalUpdatedAt, root.AtualizadoEm);
        Assert.Single(await db.Usuarios.IgnoreQueryFilters().Where(u => u.AdministradorRaiz).ToListAsync());
    }

    [Fact]
    public async Task SeedAsync_StopsWithoutTransferringRootWhenExistingRootDiffersFromConfiguration()
    {
        await using var db = CreateDb();
        var existingRoot = MakeUser("existing-root@example.org", isRoot: true);
        var configuredAdmin = MakeUser("configured@example.org");
        db.Usuarios.AddRange(existingRoot, configuredAdmin);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeeder(db, configuredAdmin.Email).SeedAsync(isDevelopment: false));

        Assert.True(existingRoot.AdministradorRaiz);
        Assert.False(configuredAdmin.AdministradorRaiz);
        Assert.Single(await db.Usuarios.IgnoreQueryFilters().Where(u => u.AdministradorRaiz).ToListAsync());
    }

    [Theory]
    [InlineData("inactive")]
    [InlineData("deleted")]
    [InlineData("wrong-role")]
    public async Task SeedAsync_StopsWhenExistingRootIsInvalidWithoutGrantingAnotherAccount(string invalidity)
    {
        await using var db = CreateDb();
        var invalidRoot = invalidity switch
        {
            "inactive" => MakeUser("old-root@example.org", active: false, isRoot: true),
            "deleted" => MakeUser("old-root@example.org", deletedAt: DateTimeOffset.UtcNow, isRoot: true),
            "wrong-role" => MakeUser("old-root@example.org", role: PapelUsuario.Professor, isRoot: true),
            _ => throw new ArgumentOutOfRangeException(nameof(invalidity))
        };
        var configuredAdmin = MakeUser("configured@example.org");
        db.Usuarios.AddRange(invalidRoot, configuredAdmin);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeeder(db, configuredAdmin.Email).SeedAsync(isDevelopment: false));

        Assert.True(invalidRoot.AdministradorRaiz);
        Assert.False(configuredAdmin.AdministradorRaiz);
        Assert.Single(await db.Usuarios.IgnoreQueryFilters().Where(u => u.AdministradorRaiz).ToListAsync());
    }
}
