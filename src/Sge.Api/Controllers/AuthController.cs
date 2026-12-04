using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Application.Services;

namespace Sge.Api.Controllers;

[Route("api/auth")]
public sealed class AuthController : ApiControllerBase
{
    private const string RefreshCookieName = "sge_refresh";

    private readonly AuthService _authService;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _configuration;

    public AuthController(
        AuthService authService,
        IWebHostEnvironment env,
        IConfiguration configuration)
    {
        _authService = authService;
        _env = env;
        _configuration = configuration;
    }

    [AllowAnonymous]
    [HttpGet("admin-bootstrap-status")]
    public ActionResult<ApiResponse<AdminBootstrapStatusDto>> GetAdminBootstrapStatus()
    {
        return OkEnvelope(new AdminBootstrapStatusDto
        {
            RequiresSetup = false,
            HasPasscodeLogin = false
        });
    }

    [AllowAnonymous]
    [HttpPost("register/student")]
    public async Task<ActionResult<ApiResponse<UserDto>>> RegisterStudent(
        [FromBody] RegisterStudentRequestDto dto,
        CancellationToken ct)
    {
        var autoConfirmEmail = _env.IsDevelopment() && _configuration.GetValue<bool>("Auth:AutoConfirmEmails");
        var created = await _authService.RegisterStudentAsync(dto, ct, autoConfirmEmail);
        var message = autoConfirmEmail
            ? "Cadastro realizado com sucesso. Você já pode entrar."
            : "Cadastro realizado com sucesso. Confirme seu e-mail para entrar.";
        return CreatedEnvelope(created, message);
    }

    [AllowAnonymous]
    [HttpPost("register/teacher")]
    public async Task<ActionResult<ApiResponse<UserDto>>> RegisterTeacher(
        [FromBody] RegisterTeacherRequestDto dto,
        CancellationToken ct)
    {
        var autoConfirmEmail = _env.IsDevelopment() && _configuration.GetValue<bool>("Auth:AutoConfirmEmails");
        var created = await _authService.RegisterTeacherAsync(dto, ct, autoConfirmEmail);
        var message = autoConfirmEmail
            ? "Cadastro docente realizado com sucesso. Você já pode entrar."
            : "Cadastro docente realizado com sucesso. Confirme seu e-mail para entrar.";
        return CreatedEnvelope(created, message);
    }

    [AllowAnonymous]
    [HttpPost("confirm-email")]
    public async Task<ActionResult<ApiResponse<EmailConfirmationResultDto>>> ConfirmEmail(
        [FromBody] ConfirmEmailRequestDto dto,
        CancellationToken ct)
    {
        var result = await _authService.ConfirmEmailAsync(dto.Token, ct);
        return OkEnvelope(result, "E-mail confirmado com sucesso.");
    }

    [AllowAnonymous]
    [HttpPost("confirmation-email")]
    public async Task<ActionResult<ApiResponse<object?>>> RequestConfirmationEmail(
        [FromBody] ConfirmationEmailRequestDto dto,
        CancellationToken ct)
    {
        await _authService.RequestConfirmationEmailAsync(dto.Email, ct);
        return OkEnvelope<object?>(null, "Se o cadastro existir e estiver pendente, enviaremos um novo e-mail de confirmação.");
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<ApiResponse<AuthSessionDto>>> Login(
        [FromBody] LoginRequestDto dto,
        CancellationToken ct)
    {
        var session = await _authService.LoginAsync(dto, CurrentMetadata, ct);
        SetRefreshCookie(session.RawRefreshToken, session.RefreshTokenExpiresAt);
        return OkEnvelope(session);
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<ActionResult<ApiResponse<AuthSessionDto>>> Refresh(CancellationToken ct)
    {
        Request.Cookies.TryGetValue(RefreshCookieName, out var rawRefresh);
        try
        {
            var session = await _authService.RefreshAsync(rawRefresh, CurrentMetadata, ct);
            SetRefreshCookie(session.RawRefreshToken, session.RefreshTokenExpiresAt);
            return OkEnvelope(session);
        }
        catch
        {
            ClearRefreshCookie();
            throw;
        }
    }

    [AllowAnonymous]
    [HttpPost("logout")]
    public async Task<ActionResult<ApiResponse<object?>>> Logout(CancellationToken ct)
    {
        Request.Cookies.TryGetValue(RefreshCookieName, out var rawRefresh);
        await _authService.LogoutAsync(rawRefresh, ct);
        ClearRefreshCookie();
        return OkEnvelope<object?>(null);
    }

    [AllowAnonymous]
    [HttpPost("forgot-password")]
    public async Task<ActionResult<ApiResponse<object?>>> ForgotPassword(
        [FromBody] ForgotPasswordRequestDto dto,
        CancellationToken ct)
    {
        await _authService.ForgotPasswordAsync(dto.Email, ct);
        return OkEnvelope<object?>(null, "Instruções enviadas.");
    }

    [AllowAnonymous]
    [HttpPost("reset-password")]
    public async Task<ActionResult<ApiResponse<object?>>> ResetPassword(
        [FromBody] ResetPasswordRequestDto dto,
        CancellationToken ct)
    {
        await _authService.ResetPasswordAsync(dto, ct);
        ClearRefreshCookie();
        return OkEnvelope<object?>(null, "Senha atualizada com sucesso.");
    }

    [Authorize(Policy = "AlunoOrAbove")]
    [HttpGet("profile")]
    public async Task<ActionResult<ApiResponse<UserDto>>> GetProfile(CancellationToken ct)
    {
        var profile = await _authService.GetProfileAsync(CurrentUserId, ct);
        return OkEnvelope(profile);
    }

    private void SetRefreshCookie(string rawToken, DateTimeOffset expiresAt)
    {
        var maxAge = Math.Max(0, (int)(expiresAt - DateTimeOffset.UtcNow).TotalSeconds);
        var encoded = Uri.EscapeDataString(rawToken);
        var useSecure = Request.IsHttps || (!_env.IsDevelopment() && !_env.IsEnvironment("Testing"));

        var cookie = useSecure
            ? $"{RefreshCookieName}={encoded}; Path=/; HttpOnly; Secure; SameSite=None; Partitioned; Max-Age={maxAge}"
            : $"{RefreshCookieName}={encoded}; Path=/; HttpOnly; SameSite=Lax; Max-Age={maxAge}";

        Response.Headers.Append("Set-Cookie", cookie);
    }

    private void ClearRefreshCookie()
    {
        var useSecure = Request.IsHttps || (!_env.IsDevelopment() && !_env.IsEnvironment("Testing"));
        var cookie = useSecure
            ? $"{RefreshCookieName}=; Path=/; HttpOnly; Secure; SameSite=None; Partitioned; Max-Age=0"
            : $"{RefreshCookieName}=; Path=/; HttpOnly; SameSite=Lax; Max-Age=0";

        Response.Headers.Append("Set-Cookie", cookie);
    }
}
