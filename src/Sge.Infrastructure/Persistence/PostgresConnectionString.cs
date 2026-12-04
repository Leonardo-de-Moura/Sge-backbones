using Npgsql;

namespace Sge.Infrastructure.Persistence;

public static class PostgresConnectionString
{
    public static string Normalize(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "postgres" && uri.Scheme != "postgresql"))
        {
            return value;
        }

        var credentials = uri.UserInfo.Split(':', 2);
        if (credentials.Length != 2 || string.IsNullOrWhiteSpace(uri.Host))
            throw new ArgumentException("A URL de conexão PostgreSQL está incompleta.", nameof(value));

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort || uri.Port < 0 ? 5432 : uri.Port,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(credentials[0]),
            Password = Uri.UnescapeDataString(credentials[1]),
            SslMode = SslMode.Require,
            TrustServerCertificate = true
        };

        var sslMode = uri.Query
            .TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(parameter => parameter.Split('=', 2))
            .FirstOrDefault(parts => Uri.UnescapeDataString(parts[0]).Equals("sslmode", StringComparison.OrdinalIgnoreCase));

        if (sslMode is { Length: 2 })
        {
            var mode = Uri.UnescapeDataString(sslMode[1]).Replace("-", string.Empty, StringComparison.Ordinal);
            builder.SslMode = Enum.Parse<SslMode>(mode, ignoreCase: true);
            builder.TrustServerCertificate = builder.SslMode == SslMode.Require;
        }

        return builder.ConnectionString;
    }
}
