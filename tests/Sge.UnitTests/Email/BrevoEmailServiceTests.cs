using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Sge.Infrastructure.Email;
using Xunit;

namespace Sge.UnitTests.Email;

public sealed class BrevoEmailServiceTests
{
    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? RequestUri { get; private set; }
        public string? ApiKey { get; private set; }
        public string? Body { get; private set; }
        public HttpStatusCode ResponseStatusCode { get; set; } = HttpStatusCode.Created;
        public string ResponseBody { get; set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            RequestUri = request.RequestUri;
            ApiKey = request.Headers.GetValues("api-key").Single();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(ResponseStatusCode)
            {
                Content = new StringContent(ResponseBody)
            };
        }
    }

    [Fact]
    public async Task SendEmailConfirmationAsync_ShouldPostBrevoPayloadWithConfiguredLink()
    {
        const string apiKey = "unit-test-brevo-key";
        var handler = new RecordingHandler();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.brevo.com/v3/") };
        var service = CreateService(client, apiKey, "https://sge.example.test/");

        await service.SendEmailConfirmationAsync(
            "aluno@example.test",
            "Ana & Beatriz",
            "token/with+symbols");

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("https://api.brevo.com/v3/smtp/email", handler.RequestUri?.ToString());
        Assert.Equal(apiKey, handler.ApiKey);

        using var json = JsonDocument.Parse(handler.Body!);
        var root = json.RootElement;
        Assert.Equal("SGE-IFCE", root.GetProperty("sender").GetProperty("name").GetString());
        Assert.Equal("no-reply@example.test", root.GetProperty("sender").GetProperty("email").GetString());
        Assert.Equal("aluno@example.test", root.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal("Ana & Beatriz", root.GetProperty("to")[0].GetProperty("name").GetString());
        Assert.Equal("Confirme seu cadastro no SGE-IFCE", root.GetProperty("subject").GetString());
        Assert.Contains(
            "https://sge.example.test/confirmar-email?token=token%2Fwith%2Bsymbols",
            root.GetProperty("htmlContent").GetString());
    }

    [Fact]
    public async Task SendPasswordResetAsync_ShouldUseResetLinkAndConfiguredSender()
    {
        var handler = new RecordingHandler();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.brevo.com/v3/") };
        var service = CreateService(client, "test-key", "https://sge.example.test");

        await service.SendPasswordResetAsync("user@example.test", "João", "reset-token");

        using var json = JsonDocument.Parse(handler.Body!);
        var root = json.RootElement;
        Assert.Equal("Redefinição de senha — SGE-IFCE", root.GetProperty("subject").GetString());
        Assert.Equal("no-reply@example.test", root.GetProperty("sender").GetProperty("email").GetString());
        Assert.Contains(
            "https://sge.example.test/reset-password?token=reset-token",
            root.GetProperty("htmlContent").GetString());
    }

    [Fact]
    public async Task SendEmailConfirmationAsync_ShouldSkipRequestWhenApiKeyIsMissing()
    {
        var handler = new RecordingHandler();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.brevo.com/v3/") };
        var service = CreateService(client, string.Empty, "https://sge.example.test");

        await service.SendEmailConfirmationAsync("user@example.test", "User", "token");

        Assert.Null(handler.Method);
    }

    [Fact]
    public async Task SendEmailConfirmationAsync_ShouldThrowForNonSuccessStatusWithoutLeakingApiKey()
    {
        const string apiKey = "do-not-leak-this-key";
        var handler = new RecordingHandler
        {
            ResponseStatusCode = HttpStatusCode.BadRequest,
            ResponseBody = $"Rejected key {apiKey}"
        };
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.brevo.com/v3/") };
        var service = CreateService(client, apiKey, "https://sge.example.test");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendEmailConfirmationAsync("user@example.test", "User", "token"));

        Assert.DoesNotContain(apiKey, error.Message, StringComparison.Ordinal);
    }

    private static BrevoEmailService CreateService(HttpClient client, string apiKey, string frontendBaseUrl)
    {
        var configuration = new Mock<IConfiguration>();
        configuration.Setup(config => config["FRONTEND_BASE_URL"]).Returns(frontendBaseUrl);
        var settings = Options.Create(new BrevoSettings
        {
            ApiKey = apiKey,
            FromAddress = "no-reply@example.test",
            FromName = "SGE-IFCE"
        });

        return new BrevoEmailService(
            client,
            settings,
            configuration.Object,
            NullLogger<BrevoEmailService>.Instance);
    }
}
