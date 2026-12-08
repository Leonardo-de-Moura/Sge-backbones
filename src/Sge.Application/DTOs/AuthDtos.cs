using System.Text.Json.Serialization;

namespace Sge.Application.DTOs;

public sealed class UserDto
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Role { get; init; } = "Aluno";
    public string? Matricula { get; init; }
    public string? Siape { get; init; }
    public bool IsRootAdministrator { get; init; }
    public string? AvatarUrl { get; init; }
    public bool IsActive { get; init; }
    public bool EmailConfirmed { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class AuthSessionDto
{
    public string Token { get; init; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; init; }
    public UserDto User { get; init; } = new();

    [JsonIgnore]
    public string RawRefreshToken { get; init; } = string.Empty;

    [JsonIgnore]
    public DateTimeOffset RefreshTokenExpiresAt { get; init; }
}

public sealed class AdminBootstrapStatusDto
{
    public bool RequiresSetup { get; init; }
    public bool HasPasscodeLogin { get; init; }
}

public sealed class LoginRequestDto
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string? PortalRole { get; set; }
}

public sealed class RegisterStudentRequestDto
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Matricula { get; set; }
    public string Password { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class RegisterTeacherRequestDto
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Siape { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class ConfirmEmailRequestDto
{
    public string Token { get; set; } = string.Empty;
}

public sealed class EmailConfirmationResultDto
{
    public string Email { get; init; } = string.Empty;
    public string Role { get; init; } = "Aluno";
}

public sealed class ConfirmationEmailRequestDto
{
    public string Email { get; set; } = string.Empty;
}

public sealed class ForgotPasswordRequestDto
{
    public string Email { get; set; } = string.Empty;
}

public sealed class ResetPasswordRequestDto
{
    public string Token { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class UpdateProfileRequestDto
{
    public string Name { get; set; } = string.Empty;
    public string? Matricula { get; set; }
    public string? Siape { get; set; }
    public string? AvatarUrl { get; set; }
}

public sealed class ChangePasswordRequestDto
{
    public string CurrentPassword { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;
}
