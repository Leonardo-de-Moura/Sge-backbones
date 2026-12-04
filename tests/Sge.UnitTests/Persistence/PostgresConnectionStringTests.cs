using FluentAssertions;
using Sge.Infrastructure.Persistence;
using Xunit;

namespace Sge.UnitTests.Persistence;

public sealed class PostgresConnectionStringTests
{
    [Fact]
    public void Normalize_ShouldConvertPostgresUrlAndDecodeCredentials()
    {
        var normalized = new Npgsql.NpgsqlConnectionStringBuilder(
            PostgresConnectionString.Normalize("postgresql://test%40user:p%40ss%3Aword@db.example.test:5433/sge_ifce"));

        normalized.Host.Should().Be("db.example.test");
        normalized.Port.Should().Be(5433);
        normalized.Database.Should().Be("sge_ifce");
        normalized.Username.Should().Be("test@user");
        normalized.Password.Should().Be("p@ss:word");
        normalized.SslMode.Should().Be(Npgsql.SslMode.Require);
        normalized.TrustServerCertificate.Should().BeTrue();
    }

    [Fact]
    public void Normalize_ShouldAllowProviderCertificateForRequireMode()
    {
        var normalized = new Npgsql.NpgsqlConnectionStringBuilder(
            PostgresConnectionString.Normalize("postgres://user:password@db.example.test/sge_ifce?sslmode=require"));

        normalized.SslMode.Should().Be(Npgsql.SslMode.Require);
        normalized.TrustServerCertificate.Should().BeTrue();
    }

    [Fact]
    public void Normalize_ShouldPreserveVerifyFullSslModeFromUrl()
    {
        var normalized = new Npgsql.NpgsqlConnectionStringBuilder(
            PostgresConnectionString.Normalize("postgres://user:password@db.example.test/sge_ifce?sslmode=verify-full"));

        normalized.SslMode.Should().Be(Npgsql.SslMode.VerifyFull);
        normalized.TrustServerCertificate.Should().BeFalse();
    }

    [Fact]
    public void Normalize_ShouldPreserveTraditionalNpgsqlConnectionString()
    {
        const string connectionString = "Host=localhost;Port=5432;Database=sge_ifce;Username=postgres";

        PostgresConnectionString.Normalize(connectionString).Should().Be(connectionString);
    }
}
