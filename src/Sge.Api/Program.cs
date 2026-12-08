using System.Security.Claims;
using System.Text;
using System.Text.Json;
using AspNetCoreRateLimit;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using Serilog.Formatting.Compact;
using Sge.Api.Extensions;
using Sge.Api.Filters;
using Sge.Api.Middleware;
using Sge.Application.Abstractions;
using Sge.Application.Common;
using Sge.Application.Services;
using Sge.Application.Validators;
using Sge.Infrastructure.Email;
using Sge.Infrastructure.Pdf;
using Sge.Infrastructure.Persistence;
using Sge.Infrastructure.Persistence.Seed;
using Sge.Infrastructure.Reports;
using Sge.Infrastructure.Security;

var builder = WebApplication.CreateBuilder(args);

// Serilog estruturado (sem expor tokens/senhas)
builder.Host.UseSerilog((ctx, lc) =>
{
    lc.ReadFrom.Configuration(ctx.Configuration)
      .Enrich.FromLogContext()
      .Enrich.WithProperty("Service", "sge-backbone");

    if (ctx.HostingEnvironment.IsDevelopment())
    {
        lc.WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}");
    }
    else
    {
        lc.WriteTo.Console(new CompactJsonFormatter());
    }
});

// Configurações fortemente tipadas
builder.Services.Configure<JwtSettings>(options =>
{
    builder.Configuration.GetSection(JwtSettings.SectionName).Bind(options);
    var envSecret = builder.Configuration["JWT_SECRET"];
    if (!string.IsNullOrWhiteSpace(envSecret))
        options.Secret = envSecret;
    var envIssuer = builder.Configuration["JWT_ISSUER"];
    if (!string.IsNullOrWhiteSpace(envIssuer))
        options.Issuer = envIssuer;
    var envAudience = builder.Configuration["JWT_AUDIENCE"];
    if (!string.IsNullOrWhiteSpace(envAudience))
        options.Audience = envAudience;
});

builder.Services.Configure<BrevoSettings>(options =>
{
    builder.Configuration.GetSection(BrevoSettings.SectionName).Bind(options);
    var envKey = builder.Configuration["BREVO_API_KEY"];
    if (!string.IsNullOrWhiteSpace(envKey))
        options.ApiKey = envKey;
    var envFrom = builder.Configuration["EMAIL_FROM_ADDRESS"];
    if (!string.IsNullOrWhiteSpace(envFrom))
        options.FromAddress = envFrom;
    var envFromName = builder.Configuration["EMAIL_FROM_NAME"];
    if (!string.IsNullOrWhiteSpace(envFromName))
        options.FromName = envFromName;
});

// EF Core 6 + PostgreSQL
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (!string.Equals(builder.Environment.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddDbContext<SgeDbContext>(opt =>
        opt.UseNpgsql(
            string.IsNullOrWhiteSpace(connectionString)
                ? "Host=localhost;Port=5432;Database=sge_ifce;Username=postgres;Password=postgres"
                : PostgresConnectionString.Normalize(connectionString),
            npgsql => npgsql.MigrationsAssembly(typeof(SgeDbContext).Assembly.FullName)));
}

builder.Services.AddScoped<ISgeDbContext>(sp => sp.GetRequiredService<SgeDbContext>());
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserAccessor, CurrentUserAccessor>();
builder.Services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
builder.Services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
builder.Services.AddSingleton<ITokenService, TokenService>();
builder.Services.AddSingleton<ICertificatePdfGenerator, CertificatePdfGenerator>();
builder.Services.AddSingleton<IPerformanceReportExporter, PerformanceReportExporter>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddSingleton<IUniqueConstraintViolationDetector, PostgresConstraintViolationDetector>();
builder.Services.AddScoped<DatabaseSeeder>();

builder.Services.AddHttpClient<IEmailService, BrevoEmailService>(client =>
{
    client.BaseAddress = new Uri("https://api.brevo.com/v3/");
    client.Timeout = TimeSpan.FromSeconds(10);
});

// Serviços de Aplicação
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<PerfilService>();
builder.Services.AddScoped<EventoService>();
builder.Services.AddScoped<InscricaoService>();
builder.Services.AddScoped<PresencaService>();
builder.Services.AddScoped<CertificadoService>();
builder.Services.AddScoped<AdminService>();

// FluentValidation
builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();

// Rate Limiting (AspNetCoreRateLimit)
builder.Services.AddMemoryCache();
builder.Services.Configure<IpRateLimitOptions>(builder.Configuration.GetSection("IpRateLimiting"));
builder.Services.AddInMemoryRateLimiting();
builder.Services.AddSingleton<IRateLimitConfiguration, RateLimitConfiguration>();

// CORS restrito por allowlist
var allowedOriginsRaw = builder.Configuration["Cors:AllowedOrigins"]
    ?? builder.Configuration["ALLOWED_ORIGINS"]
    ?? "http://localhost:3000";
var allowedOrigins = allowedOriginsRaw
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Where(o => o != "*")
    .ToArray();

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials()
                  .WithExposedHeaders("X-Total-Count", "X-Page", "X-Page-Size", "X-Correlation-Id");
        }
    });
});

// JWT Bearer Authentication
var jwtSecret = builder.Configuration["JWT_SECRET"] ?? builder.Configuration["Jwt:Secret"];
var jwtIssuer = builder.Configuration["JWT_ISSUER"] ?? builder.Configuration["Jwt:Issuer"] ?? "sge-backbone";
var jwtAudience = builder.Configuration["JWT_AUDIENCE"] ?? builder.Configuration["Jwt:Audience"] ?? "sge-ifce-frontend";

if (string.IsNullOrWhiteSpace(jwtSecret) || jwtSecret.Length < 32)
{
    if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"))
    {
        // Chave efêmera apenas para inicialização local/testes quando JWT_SECRET não estiver no ambiente
        jwtSecret = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
        builder.Configuration["Jwt:Secret"] = jwtSecret;
    }
    else
    {
        throw new InvalidOperationException("JWT_SECRET é obrigatório em produção e deve ter pelo menos 32 caracteres.");
    }
}

var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret));
var jsonCamelOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing");
        options.SaveToken = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.Zero,
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.NameIdentifier
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var sub = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                          ?? context.Principal?.FindFirstValue("sub");
                if (!Guid.TryParse(sub, out var userId))
                {
                    context.Fail("Token inválido.");
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<ISgeDbContext>();
                var user = await db.Usuarios.AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => new { u.Ativo })
                    .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                if (user is null || !user.Ativo)
                {
                    context.Fail("Conta inativa ou inexistente.");
                }
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json; charset=utf-8";
                var payload = ApiResponse<object?>.Fail("Sessão não autenticada ou expirada.");
                await context.Response.WriteAsync(JsonSerializer.Serialize(payload, jsonCamelOptions));
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json; charset=utf-8";
                var payload = ApiResponse<object?>.Fail("Você não tem permissão para acessar este recurso.");
                await context.Response.WriteAsync(JsonSerializer.Serialize(payload, jsonCamelOptions));
            }
        };
    });

// Autorização hierárquica
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
    options.AddPolicy("AlunoOrAbove", p => p.RequireRole("Aluno", "Professor", "Administrador"));
    options.AddPolicy("ProfessorOrAbove", p => p.RequireRole("Professor", "Administrador"));
    options.AddPolicy("AdminOnly", p => p.RequireRole("Administrador"));
});

builder.Services.AddControllers(options =>
{
    options.Filters.Add<FluentValidationActionFilter>();
})
.ConfigureApiBehaviorOptions(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState.Values
            .SelectMany(v => v.Errors)
            .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Requisição inválida." : e.ErrorMessage)
            .Distinct()
            .ToList();
        var payload = ApiResponse<object?>.Fail(errors.FirstOrDefault() ?? "Requisição inválida.", errors);
        return new BadRequestObjectResult(payload);
    };
});

// Swagger exclusivamente em Development
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "SGE-IFCE Backbone API",
            Version = "v1",
            Description = "API REST do Sistema de Gerenciamento de Eventos do IFCE"
        });
        c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Informe o access token JWT: Bearer {token}"
        });
        c.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
                },
                Array.Empty<string>()
            }
        });
    });
}

var app = builder.Build();

// Migration e Seed inicial seguros
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SgeDbContext>();
    if (db.Database.IsRelational())
    {
        var pendingMigrations = (await db.Database.GetPendingMigrationsAsync()).ToArray();
        if (pendingMigrations.Length > 0)
        {
            if (app.Environment.IsDevelopment())
            {
                await db.Database.MigrateAsync();
            }
            else
            {
                throw new InvalidOperationException(
                    $"O banco possui migrations pendentes ({string.Join(", ", pendingMigrations)}). " +
                    "Aplique-as manualmente antes de iniciar a API em ambiente não Development.");
            }
        }
    }
    else
    {
        await db.Database.EnsureCreatedAsync();
    }

    var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
    await seeder.SeedAsync(app.Environment.IsDevelopment());
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();

if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
{
    app.UseHsts();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();
app.UseCors("FrontendPolicy");
app.UseIpRateLimiting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program { }
