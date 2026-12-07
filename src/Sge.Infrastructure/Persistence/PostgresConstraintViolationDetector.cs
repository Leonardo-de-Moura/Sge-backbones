using Npgsql;
using Sge.Application.Abstractions;

namespace Sge.Infrastructure.Persistence;

public sealed class PostgresConstraintViolationDetector : IUniqueConstraintViolationDetector
{
    public bool IsViolation(Exception exception, string constraintName)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgresException &&
                postgresException.SqlState == PostgresErrorCodes.UniqueViolation &&
                string.Equals(postgresException.ConstraintName, constraintName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
