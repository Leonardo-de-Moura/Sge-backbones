using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Infrastructure.Persistence;
using Xunit;

namespace Sge.IntegrationTests;

public sealed class EndToEndApiTests : IClassFixture<SgeApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly SgeApiFactory _factory;

    public EndToEndApiTests(SgeApiFactory factory)
    {
        _factory = factory;
    }

    private static string UniqueEmail(string prefix) => $"{prefix}.{Guid.NewGuid():N}@ifce.edu.br";

    private static async Task<T> ReadEnvelopeAsync<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        var envelope = JsonSerializer.Deserialize<ApiResponse<T>>(body, JsonOpts);
        envelope.Should().NotBeNull($"body was: {body}");
        envelope!.Success.Should().BeTrue($"unexpected failure body: {body}");
        return envelope.Data!;
    }

    [Fact]
    public async Task HealthAndUnauthenticatedGuards_ShouldBehaveCorrectly()
    {
        using var client = _factory.CreateIsolatedClient("10.20.1.1");

        var health = await client.GetAsync("/health");
        health.StatusCode.Should().Be(HttpStatusCode.OK);
        var healthJson = await health.Content.ReadAsStringAsync();
        healthJson.Should().Contain("\"status\":\"ok\"");

        var protectedResp = await client.GetAsync("/api/perfil");
        protectedResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task StudentAuthLifecycle_RegisterConfirmLoginRefreshLogout_ShouldWorkEndToEnd()
    {
        using var client = _factory.CreateIsolatedClient("10.20.1.2");
        var email = UniqueEmail("aluno");
        var password = $"StuPass@{Guid.NewGuid():N}1";

        // 1. Register Student
        var regResp = await client.PostAsJsonAsync("/api/auth/register/student", new RegisterStudentRequestDto
        {
            Name = "Lucas Fernandes",
            Email = email,
            Matricula = $"2026{Random.Shared.Next(10000, 99999)}",
            Password = password,
            ConfirmPassword = password
        });
        regResp.StatusCode.Should().Be(HttpStatusCode.Created);

        // 2. Login blocked until email confirmation
        var preConfirmLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto
        {
            Email = email,
            Password = password
        });
        preConfirmLogin.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Confirm email
        var token = _factory.EmailService.PopLatestConfirmationToken(email);
        var confirmResp = await client.PostAsJsonAsync("/api/auth/confirm-email", new ConfirmEmailRequestDto { Token = token });
        confirmResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var confirmation = await ReadEnvelopeAsync<EmailConfirmationResultDto>(confirmResp);
        confirmation.Email.Should().Be(email);
        confirmation.Role.Should().Be("Aluno");

        // 4. Login
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto
        {
            Email = email,
            Password = password
        });
        loginResp.StatusCode.Should().Be(HttpStatusCode.OK);
        loginResp.Headers.Contains("Set-Cookie").Should().BeTrue();
        var session = await ReadEnvelopeAsync<AuthSessionDto>(loginResp);
        session.User.Role.Should().Be("Aluno");

        // 5. Authenticated profile & RBAC rejection on admin route
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        var profileResp = await client.GetAsync("/api/auth/profile");
        profileResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var adminForbidden = await client.GetAsync("/api/admin/metricas");
        adminForbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 6. Refresh using HttpOnly cookie
        var refreshResp = await client.PostAsync("/api/auth/refresh", content: null);
        refreshResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshed = await ReadEnvelopeAsync<AuthSessionDto>(refreshResp);
        refreshed.Token.Should().NotBeNullOrWhiteSpace();

        // 7. Logout revokes cookie
        var logoutResp = await client.PostAsync("/api/auth/logout", content: null);
        logoutResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var postLogoutRefresh = await client.PostAsync("/api/auth/refresh", content: null);
        postLogoutRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task EventRegistrationQrCheckInCertificateAndAdminAudit_ShouldWorkEndToEnd()
    {
        using var teacherClient = _factory.CreateIsolatedClient("10.20.1.3");
        using var studentClient = _factory.CreateIsolatedClient("10.20.1.4");
        using var adminClient = _factory.CreateIsolatedClient("10.20.1.5");

        // Setup Teacher
        var teacherEmail = UniqueEmail("prof");
        var teacherPass = $"ProfPass@{Guid.NewGuid():N}1";
        (await teacherClient.PostAsJsonAsync("/api/auth/register/teacher", new RegisterTeacherRequestDto
        {
            Name = "Prof. Helena Costa",
            Email = teacherEmail,
            Siape = $"{Random.Shared.Next(1000000, 9999999)}",
            Password = teacherPass,
            ConfirmPassword = teacherPass
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        var tTok = _factory.EmailService.PopLatestConfirmationToken(teacherEmail);
        (await teacherClient.PostAsJsonAsync("/api/auth/confirm-email", new ConfirmEmailRequestDto { Token = tTok })).EnsureSuccessStatusCode();
        var tLogin = await teacherClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = teacherEmail, Password = teacherPass });
        var tSession = await ReadEnvelopeAsync<AuthSessionDto>(tLogin);
        teacherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tSession.Token);

        // Setup Student
        var studentEmail = UniqueEmail("est");
        var studentPass = $"StuPass@{Guid.NewGuid():N}1";
        (await studentClient.PostAsJsonAsync("/api/auth/register/student", new RegisterStudentRequestDto
        {
            Name = "Rafael Moreira",
            Email = studentEmail,
            Matricula = $"2026{Random.Shared.Next(10000, 99999)}",
            Password = studentPass,
            ConfirmPassword = studentPass
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        var sTok = _factory.EmailService.PopLatestConfirmationToken(studentEmail);
        (await studentClient.PostAsJsonAsync("/api/auth/confirm-email", new ConfirmEmailRequestDto { Token = sTok })).EnsureSuccessStatusCode();
        var sLogin = await studentClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = studentEmail, Password = studentPass });
        var sSession = await ReadEnvelopeAsync<AuthSessionDto>(sLogin);
        studentClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sSession.Token);

        // 1. Teacher creates event & generates QR Code
        var tooSoonStart = DateTimeOffset.UtcNow.AddHours(23);
        var tooSoonResp = await teacherClient.PostAsJsonAsync("/api/events", new CreateEventRequestDto
        {
            Title = "Evento com antecedência inválida",
            Description = "A API também deve validar a janela mínima de criação.",
            Category = "Seminário",
            Modality = "Presencial",
            StartDate = tooSoonStart,
            EndDate = tooSoonStart.AddHours(1),
            Workload = "1 hora",
            Location = "Auditório Central",
            TotalSlots = 10
        });
        tooSoonResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var shortStart = DateTimeOffset.UtcNow.AddHours(30);
        var tooShortResp = await teacherClient.PostAsJsonAsync("/api/events", new CreateEventRequestDto
        {
            Title = "Evento com duração inválida",
            Description = "A API deve rejeitar durações inferiores a quinze minutos.",
            Category = "Seminário",
            Modality = "Presencial",
            StartDate = shortStart,
            EndDate = shortStart.AddMinutes(14),
            Workload = "1 hora",
            Location = "Auditório Central",
            TotalSlots = 10
        });
        tooShortResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var createEvResp = await teacherClient.PostAsJsonAsync("/api/events", new CreateEventRequestDto
        {
            Title = "Encontro de Engenharia de Software",
            Description = "Palestras técnicas sobre arquitetura limpa e testes automatizados.",
            Category = "Seminário",
            Modality = "Presencial",
            StartDate = DateTimeOffset.UtcNow.AddHours(25),
            EndDate = DateTimeOffset.UtcNow.AddHours(29),
            Workload = "4 horas",
            Location = "Auditório Central",
            TotalSlots = 40
        });
        createEvResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdEvent = await ReadEnvelopeAsync<EventDto>(createEvResp);

        // Seed an in-progress event in the isolated InMemory database for the QR flow.
        // The public create API correctly refuses events that start less than 24 hours ahead.
        var liveStart = DateTimeOffset.UtcNow.AddHours(-2);
        var liveEntity = new Evento
        {
            Id = Guid.NewGuid(),
            OrganizadorId = Guid.Parse(tSession.User.Id),
            Titulo = "Evento em Andamento",
            Descricao = "Evento semeado no banco de teste para validar o check-in QR.",
            Categoria = "Seminário",
            Modalidade = ModalidadeEvento.Presencial,
            DataInicio = liveStart,
            DataFim = DateTimeOffset.UtcNow.AddHours(4),
            CargaHoraria = "4 horas",
            CargaHorariaHoras = 4,
            Local = "Auditório Central",
            TotalVagas = 40,
            Status = StatusEvento.Aberto,
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SgeDbContext>();
            db.Eventos.Add(liveEntity);
            await db.SaveChangesAsync();
        }
        var liveEvent = new EventDto { Id = liveEntity.Id.ToString() };

        var qrResp = await teacherClient.PostAsJsonAsync($"/api/events/{liveEvent.Id}/qrcode", new GenerateQrCodeRequestDto());
        qrResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var qrDto = await ReadEnvelopeAsync<EventQrCodeDto>(qrResp);

        // 2. Student enrolls and checks in via QR Code
        var enrollResp = await studentClient.PostAsJsonAsync("/api/registrations", new CreateRegistrationRequestDto
        {
            EventId = Guid.Parse(liveEvent.Id)
        });
        enrollResp.StatusCode.Should().Be(HttpStatusCode.Created);

        var checkInResp = await studentClient.PostAsJsonAsync("/api/attendance/check-in", new QrCheckInRequestDto
        {
            Token = qrDto.Token,
            Name = "Rafael Moreira",
            Email = studentEmail
        });
        checkInResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var checkInData = await ReadEnvelopeAsync<CheckInResultDto>(checkInResp);
        checkInData.Status.Should().Be("aguardando_aprovacao");
        checkInData.AlreadyRegistered.Should().BeFalse();

        var duplicateCheckInResp = await studentClient.PostAsJsonAsync("/api/attendance/check-in", new QrCheckInRequestDto
        {
            Token = qrDto.Token,
            Name = "Rafael Moreira",
            Email = studentEmail
        });
        duplicateCheckInResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadEnvelopeAsync<CheckInResultDto>(duplicateCheckInResp)).AlreadyRegistered.Should().BeTrue();

        // End the event, then require the responsible teacher to approve the captured check-in.
        var endEventResp = await teacherClient.PutAsJsonAsync($"/api/events/{liveEvent.Id}", new UpdateEventRequestDto
        {
            EndDate = DateTimeOffset.UtcNow.AddMinutes(-1)
        });
        endEventResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var lateCheckInResp = await studentClient.PostAsJsonAsync("/api/attendance/check-in", new QrCheckInRequestDto
        {
            Token = qrDto.Token,
            Name = "Rafael Moreira",
            Email = studentEmail
        });
        lateCheckInResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var registration = await ReadEnvelopeAsync<RegistrationDto>(enrollResp);
        var approveResp = await teacherClient.SendAsync(new HttpRequestMessage(
            HttpMethod.Patch,
            $"/api/attendance/{registration.Id}")
        {
            Content = JsonContent.Create(new UpdateAttendanceRequestDto { Status = "presente" })
        });
        approveResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadEnvelopeAsync<ParticipantAttendanceDto>(approveResp)).Status.Should().Be("presente");

        // 3. Teacher issues certificates
        var issueResp = await teacherClient.PostAsJsonAsync("/api/certificates/issue", new IssueCertificatesRequestDto
        {
            EventId = Guid.Parse(liveEvent.Id)
        });
        issueResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var issueResult = await ReadEnvelopeAsync<IssueResultDto>(issueResp);
        issueResult.TotalIssued.Should().Be(1);
        var validationCode = issueResult.IssuedCodes.Single();

        // 4. Anonymous validation & Student PDF download
        using var anonClient = _factory.CreateIsolatedClient("10.20.1.6");
        var valResp = await anonClient.GetAsync($"/api/certificates/validate/{validationCode}");
        valResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var validated = await ReadEnvelopeAsync<ValidatedCertificateDto>(valResp);
        validated.Valid.Should().BeTrue();

        var myCertsResp = await studentClient.GetAsync("/api/certificates/my");
        var myCerts = await ReadEnvelopeAsync<List<CertificateItemDto>>(myCertsResp);
        var certId = myCerts.Single().Id;

        var pdfResp = await studentClient.GetAsync($"/api/certificates/{certId}/download");
        pdfResp.StatusCode.Should().Be(HttpStatusCode.OK);
        pdfResp.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Encoding.ASCII.GetString(pdfBytes.Take(8).ToArray()).Should().StartWith("%PDF-1.4");

        // 5. Seeded Admin logs in, inspects metrics, revokes certificate, checks audit logs
        var admLogin = await adminClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto
        {
            Email = _factory.AdminEmail,
            Password = _factory.AdminPassword
        });
        admLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        var admSession = await ReadEnvelopeAsync<AuthSessionDto>(admLogin);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admSession.Token);
        admSession.User.IsRootAdministrator.Should().BeTrue();

        using var demoteRootRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/admin/usuarios/{admSession.User.Id}/papel")
        {
            Content = JsonContent.Create(new UpdateUserRoleRequestDto { Role = "Aluno" })
        };
        (await adminClient.SendAsync(demoteRootRequest)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var deactivateRootRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/admin/usuarios/{admSession.User.Id}/status")
        {
            Content = JsonContent.Create(new UpdateUserStatusRequestDto { IsActive = false })
        };
        (await adminClient.SendAsync(deactivateRootRequest)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var metricsResp = await adminClient.GetAsync("/api/admin/metricas");
        metricsResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var metrics = await ReadEnvelopeAsync<AdminMetricsDto>(metricsResp);
        metrics.TotalUsers.Should().BeGreaterThanOrEqualTo(3);

        using var revokeRequest = new HttpRequestMessage(HttpMethod.Patch, $"/api/admin/certificados/{certId}/revogar")
        {
            Content = JsonContent.Create(new RevokeCertificateRequestDto
            {
                Reason = "Teste de auditoria"
            })
        };
        var revokeResp = await adminClient.SendAsync(revokeRequest);
        revokeResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var valAfterRevoke = await anonClient.GetAsync($"/api/certificates/validate/{validationCode}");
        valAfterRevoke.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var auditResp = await adminClient.GetAsync("/api/admin/auditoria?limit=20");
        auditResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var audits = await ReadEnvelopeAsync<List<AuditLogEntryDto>>(auditResp);
        audits.Should().Contain(a => a.Action == "REVOGAR_CERTIFICADO");
    }
}
