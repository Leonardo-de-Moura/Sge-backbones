using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Sge.Application.Abstractions;
using Sge.Application.DTOs;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Infrastructure.Persistence;
using Sge.Infrastructure.Security;

namespace Sge.IntegrationTests;

public sealed class FakeEmailService : IEmailService
{
    public ConcurrentDictionary<string, ConcurrentQueue<string>> ConfirmationTokens { get; } = new(StringComparer.OrdinalIgnoreCase);
    public ConcurrentDictionary<string, ConcurrentQueue<string>> PasswordResetTokens { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Task SendEmailConfirmationAsync(string toEmail, string recipientName, string rawToken, CancellationToken ct = default)
    {
        var queue = ConfirmationTokens.GetOrAdd(toEmail, _ => new ConcurrentQueue<string>());
        queue.Enqueue(rawToken);
        return Task.CompletedTask;
    }

    public Task SendPasswordResetAsync(string toEmail, string recipientName, string rawToken, CancellationToken ct = default)
    {
        var queue = PasswordResetTokens.GetOrAdd(toEmail, _ => new ConcurrentQueue<string>());
        queue.Enqueue(rawToken);
        return Task.CompletedTask;
    }

    public Task SendEventUpdateAsync(string toEmail, string recipientName, EventUpdateEmailDto message, CancellationToken ct = default)
        => Task.CompletedTask;

    public string PopLatestConfirmationToken(string email)
    {
        if (ConfirmationTokens.TryGetValue(email, out var queue))
        {
            string? latest = null;
            while (queue.TryDequeue(out var item)) latest = item;
            if (latest is not null) return latest;
        }
        throw new InvalidOperationException($"Nenhum token de confirmação encontrado para {email}.");
    }

    public string PopLatestResetToken(string email)
    {
        if (PasswordResetTokens.TryGetValue(email, out var queue))
        {
            string? latest = null;
            while (queue.TryDequeue(out var item)) latest = item;
            if (latest is not null) return latest;
        }
        throw new InvalidOperationException($"Nenhum token de redefinição encontrado para {email}.");
    }
}

public sealed class SgeApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"sge-integration-{Guid.NewGuid():N}";
    private readonly string _jwtSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    public FakeEmailService EmailService { get; } = new();
    public string AdminEmail { get; } = "admin.integracao@ifce.edu.br";
    public string AdminPassword { get; } = $"AdmTest@{Guid.NewGuid():N}1!";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JWT_SECRET"] = _jwtSecret,
                ["JWT_ISSUER"] = "sge-backbone-it",
                ["JWT_AUDIENCE"] = "sge-ifce-it",
                ["SEED_ADMIN_EMAIL"] = AdminEmail,
                ["SEED_ADMIN_PASSWORD"] = AdminPassword,
                ["SEED_ADMIN_NAME"] = "Administrador Integração",
                ["Cors:AllowedOrigins"] = "http://localhost:3000"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<JwtSettings>(options =>
            {
                options.Secret = _jwtSecret;
                options.Issuer = "sge-backbone-it";
                options.Audience = "sge-ifce-it";
            });
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.TokenValidationParameters.IssuerSigningKey =
                    new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtSecret));
                options.TokenValidationParameters.ValidIssuer = "sge-backbone-it";
                options.TokenValidationParameters.ValidAudience = "sge-ifce-it";
            });

            services.RemoveAll<DbContextOptions<SgeDbContext>>();
            services.RemoveAll<SgeDbContext>();
            services.AddDbContext<SgeDbContext>(opt => opt.UseInMemoryDatabase(_dbName));

            services.RemoveAll<IEmailService>();
            services.AddSingleton<IEmailService>(EmailService);
        });
    }

    public HttpClient CreateIsolatedClient(string fakeIp = "10.20.0.1")
    {
        EnsureConfiguredAdminExists();
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add("X-Forwarded-For", fakeIp);
        return client;
    }

    private void EnsureConfiguredAdminExists()
    {
        var options = new DbContextOptionsBuilder<SgeDbContext>()
            .UseInMemoryDatabase(_dbName)
            .Options;
        using var db = new SgeDbContext(options);
        if (db.Usuarios.IgnoreQueryFilters().Any(u => u.Email == AdminEmail)) return;

        var now = DateTimeOffset.UtcNow;
        db.Usuarios.Add(new Usuario
        {
            Id = Guid.NewGuid(),
            Nome = "Administrador Integração",
            Email = AdminEmail,
            SenhaHash = new BcryptPasswordHasher().Hash(AdminPassword),
            Papel = PapelUsuario.Administrador,
            Siape = "ADM-IT-0001",
            EmailConfirmado = true,
            Ativo = true,
            CriadoEm = now,
            AtualizadoEm = now
        });
        db.SaveChanges();
    }
}
