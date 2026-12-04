namespace Sge.Domain.Exceptions;

public abstract class AppException : Exception
{
    public int StatusCode { get; }
    public IReadOnlyList<string> Errors { get; }

    protected AppException(string message, int statusCode, IReadOnlyList<string>? errors = null)
        : base(message)
    {
        StatusCode = statusCode;
        Errors = errors ?? new[] { message };
    }
}

public sealed class BusinessRuleException : AppException
{
    public BusinessRuleException(string message, IReadOnlyList<string>? errors = null)
        : base(message, 400, errors) { }
}

public sealed class UnauthorizedException : AppException
{
    public UnauthorizedException(string message = "Sessão não autenticada ou expirada.")
        : base(message, 401) { }
}

public sealed class ForbiddenException : AppException
{
    public ForbiddenException(string message = "Você não possui permissão para realizar esta ação.")
        : base(message, 403) { }
}

public sealed class NotFoundException : AppException
{
    public NotFoundException(string message)
        : base(message, 404) { }
}

public sealed class ConflictException : AppException
{
    public ConflictException(string message)
        : base(message, 409) { }
}

public sealed class AccountLockedException : AppException
{
    public AccountLockedException(string message)
        : base(message, 423) { }
}
