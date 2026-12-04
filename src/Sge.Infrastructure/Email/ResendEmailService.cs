using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sge.Application.Abstractions;

namespace Sge.Infrastructure.Email;

public sealed class ResendSettings
{
    public const string SectionName = "Resend";
    public string ApiKey { get; set; } = string.Empty;
    public string FromEmail { get; set; } = "no-reply@sge-ifce.edu.br";
}

public sealed class ResendEmailService : IEmailService
{
    private readonly HttpClient _httpClient;
    private readonly ResendSettings _settings;
    private readonly string _frontendUrl;
    private readonly ILogger<ResendEmailService> _logger;

    public ResendEmailService(
        HttpClient httpClient,
        IOptions<ResendSettings> options,
        IConfiguration configuration,
        ILogger<ResendEmailService> logger)
    {
        _httpClient = httpClient;
        _settings = options.Value;
        _frontendUrl = (configuration["FrontendUrl"] ?? configuration["FRONTEND_URL"] ?? "http://localhost:3000").TrimEnd('/');
        _logger = logger;
    }

    public Task SendEmailConfirmationAsync(string toEmail, string recipientName, string rawToken, CancellationToken ct = default)
    {
        var encodedToken = Uri.EscapeDataString(rawToken);
        var confirmUrl = $"{_frontendUrl}/confirmar-email?token={encodedToken}";
        var safeName = HtmlEncoder.Default.Encode(recipientName);
        var safeUrl = HtmlEncoder.Default.Encode(confirmUrl);

        var html = $@"
            <div style=""font-family: Inter, Arial, sans-serif; color: #1A1A1A; max-width: 560px; margin: 0 auto;"">
              <h2 style=""color: #006A38;"">SGE-IFCE — Confirmação de Cadastro</h2>
              <p>Olá, <strong>{safeName}</strong>,</p>
              <p>Para ativar seu acesso ao Sistema de Gerenciamento de Eventos do IFCE, confirme seu e-mail institucional no link abaixo:</p>
              <p style=""margin: 24px 0;"">
                <a href=""{safeUrl}"" style=""background:#006A38;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none;font-weight:600;"">Confirmar e-mail</a>
              </p>
              <p style=""font-size:12px;color:#666;"">Este link expira em 24 horas. Se você não solicitou este cadastro, ignore esta mensagem.</p>
            </div>";

        return SendEmailAsync(toEmail, "Confirme seu cadastro no SGE-IFCE", html, ct);
    }

    public Task SendPasswordResetAsync(string toEmail, string recipientName, string rawToken, CancellationToken ct = default)
    {
        var encodedToken = Uri.EscapeDataString(rawToken);
        var resetUrl = $"{_frontendUrl}/reset-password?token={encodedToken}";
        var safeName = HtmlEncoder.Default.Encode(recipientName);
        var safeUrl = HtmlEncoder.Default.Encode(resetUrl);

        var html = $@"
            <div style=""font-family: Inter, Arial, sans-serif; color: #1A1A1A; max-width: 560px; margin: 0 auto;"">
              <h2 style=""color: #006A38;"">SGE-IFCE — Redefinição de Senha</h2>
              <p>Olá, <strong>{safeName}</strong>,</p>
              <p>Recebemos uma solicitação para redefinir sua senha no SGE-IFCE. Clique no botão abaixo para continuar:</p>
              <p style=""margin: 24px 0;"">
                <a href=""{safeUrl}"" style=""background:#006A38;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none;font-weight:600;"">Redefinir senha</a>
              </p>
              <p style=""font-size:12px;color:#666;"">Este link expira em 30 minutos e pode ser usado apenas uma vez.</p>
            </div>";

        return SendEmailAsync(toEmail, "Redefinição de senha — SGE-IFCE", html, ct);
    }

    private async Task SendEmailAsync(string toEmail, string subject, string html, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            _logger.LogWarning("RESEND_API_KEY não configurada. Envio de e-mail para {ToEmail} ignorado (assunto: {Subject}).", toEmail, subject);
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "emails");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);
        request.Content = JsonContent.Create(new
        {
            from = _settings.FromEmail,
            to = new[] { toEmail },
            subject,
            html
        });

        var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("Falha ao enviar e-mail via Resend. Status={StatusCode}, Body={Body}", (int)response.StatusCode, body);
            throw new InvalidOperationException("Não foi possível enviar o e-mail transacional no momento.");
        }
    }
}
