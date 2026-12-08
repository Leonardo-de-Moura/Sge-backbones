using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sge.Application.Abstractions;
using Sge.Application.DTOs;

namespace Sge.Infrastructure.Email;

public sealed class BrevoSettings
{
    public const string SectionName = "Brevo";
    public string ApiKey { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = "SGE-IFCE";
}

public sealed class BrevoEmailService : IEmailService
{
    private readonly HttpClient _httpClient;
    private readonly BrevoSettings _settings;
    private readonly string _frontendBaseUrl;
    private readonly ILogger<BrevoEmailService> _logger;

    public BrevoEmailService(
        HttpClient httpClient,
        IOptions<BrevoSettings> options,
        IConfiguration configuration,
        ILogger<BrevoEmailService> logger)
    {
        _httpClient = httpClient;
        _settings = options.Value;
        _frontendBaseUrl = (
            configuration["FRONTEND_BASE_URL"] ??
            configuration["FrontendBaseUrl"] ??
            "http://localhost:3000"
        ).TrimEnd('/');
        _logger = logger;
    }

    public Task SendEmailConfirmationAsync(
        string toEmail,
        string recipientName,
        string rawToken,
        CancellationToken ct = default)
    {
        var confirmUrl = $"{_frontendBaseUrl}/confirmar-email?token={Uri.EscapeDataString(rawToken)}";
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

        return SendEmailAsync(toEmail, recipientName, "Confirme seu cadastro no SGE-IFCE", html, ct);
    }

    public Task SendPasswordResetAsync(
        string toEmail,
        string recipientName,
        string rawToken,
        CancellationToken ct = default)
    {
        var resetUrl = $"{_frontendBaseUrl}/reset-password?token={Uri.EscapeDataString(rawToken)}";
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

        return SendEmailAsync(toEmail, recipientName, "Redefinição de senha — SGE-IFCE", html, ct);
    }

    public Task SendEventUpdateAsync(
        string toEmail,
        string recipientName,
        EventUpdateEmailDto message,
        CancellationToken ct = default)
    {
        var safeName = HtmlEncoder.Default.Encode(recipientName);
        var safeTitle = HtmlEncoder.Default.Encode(message.EventTitle);
        var safeOrganizer = HtmlEncoder.Default.Encode(message.OrganizerName);
        var subjectTitle = message.EventTitle.Replace('\r', ' ').Replace('\n', ' ').Trim();
        var changes = new StringBuilder();
        foreach (var change in message.Changes)
        {
            changes.Append("<li style=\"margin:0 0 12px;\"><strong>")
                .Append(HtmlEncoder.Default.Encode(change.Field))
                .Append(":</strong><br><span style=\"color:#666;\">")
                .Append(HtmlEncoder.Default.Encode(change.PreviousValue).Replace("\n", "<br>", StringComparison.Ordinal))
                .Append("</span><br><span style=\"color:#006A38;font-weight:600;\">")
                .Append(HtmlEncoder.Default.Encode(change.CurrentValue).Replace("\n", "<br>", StringComparison.Ordinal))
                .Append("</span></li>");
        }

        var organizerLine = string.IsNullOrWhiteSpace(message.OrganizerName)
            ? string.Empty
            : $"<p>Professor responsável: <strong>{safeOrganizer}</strong></p>";
        var html = $@"
            <div style=""font-family:Arial,sans-serif;color:#1A1A1A;max-width:600px;margin:0 auto;padding:24px;line-height:1.5;"">
              <h2 style=""color:#006A38;"">SGE-IFCE — Atualização de evento</h2>
              <p>Olá, <strong>{safeName}</strong>.</p>
              <p>O evento <strong>{safeTitle}</strong>, no qual você possui uma inscrição confirmada, foi atualizado.</p>
              {organizerLine}
              <h3>Alterações realizadas</h3>
              <ul style=""padding-left:20px;"">{changes}</ul>
              <p>Acesse o SGE-IFCE para consultar os detalhes atualizados do evento.</p>
              <p>Atenciosamente,<br>Equipe SGE-IFCE</p>
            </div>";

        return SendEmailAsync(toEmail, recipientName, $"Atualização no evento: {subjectTitle}", html, ct);
    }

    private async Task SendEmailAsync(
        string toEmail,
        string recipientName,
        string subject,
        string html,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            _logger.LogWarning(
                "BREVO_API_KEY não configurada. Envio de e-mail para {ToEmail} ignorado (assunto: {Subject}).",
                toEmail,
                subject);
            return;
        }

        if (string.IsNullOrWhiteSpace(_settings.FromAddress))
            throw new InvalidOperationException("EMAIL_FROM_ADDRESS deve ser configurado para enviar e-mails.");

        using var request = new HttpRequestMessage(HttpMethod.Post, "smtp/email");
        request.Headers.TryAddWithoutValidation("api-key", _settings.ApiKey);
        request.Content = JsonContent.Create(new
        {
            sender = new { name = _settings.FromName, email = _settings.FromAddress },
            to = new[] { new { email = toEmail, name = recipientName } },
            subject,
            htmlContent = html
        });

        using var response = await _httpClient.SendAsync(request, ct);
        if (response.IsSuccessStatusCode) return;

        var responseBody = await response.Content.ReadAsStringAsync(ct);
        var safeBody = responseBody.Replace(_settings.ApiKey, "[REDACTED]", StringComparison.Ordinal);
        _logger.LogError(
            "Falha ao enviar e-mail via Brevo. Status={StatusCode}, Body={Body}",
            (int)response.StatusCode,
            safeBody);
        throw new InvalidOperationException("Não foi possível enviar o e-mail transacional no momento.");
    }
}
