using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Sge.Application.Abstractions;
using Sge.Application.DTOs;
using Sge.Application.Services;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;
using Sge.Infrastructure.Pdf;
using Sge.Infrastructure.Reports;
using Sge.Infrastructure.Persistence;
using Sge.Infrastructure.Security;
using Xunit;

namespace Sge.UnitTests.Services;

public sealed class DomainServicesTests
{
    private sealed class FixedClock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 7, 10, 10, 0, 0, TimeSpan.Zero);
    }

    private static SgeDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<SgeDbContext>()
            .UseInMemoryDatabase($"sge-unit-domain-{Guid.NewGuid()}")
            .Options;
        return new SgeDbContext(options);
    }

    private static ITokenService CreateTokenService(IDateTimeProvider clock) =>
        new TokenService(Options.Create(new JwtSettings
        {
            Secret = "unit-test-secret-key-with-more-than-32-chars!!",
            Issuer = "sge-test",
            Audience = "sge-test",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        }), clock);

    private static Usuario MakeUser(string name, string email, PapelUsuario role) => new()
    {
        Id = Guid.NewGuid(),
        Nome = name,
        Email = email,
        SenhaHash = "hash",
        Papel = role,
        EmailConfirmado = true,
        Ativo = true,
        CriadoEm = DateTimeOffset.UtcNow,
        AtualizadoEm = DateTimeOffset.UtcNow
    };

    [Fact]
    public async Task EventoService_UpdateAsync_ShouldEnforceOwnershipAndAllowAdminOverride()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var teacher1 = MakeUser("Prof Um", "prof1@ifce.edu.br", PapelUsuario.Professor);
        var teacher2 = MakeUser("Prof Dois", "prof2@ifce.edu.br", PapelUsuario.Professor);
        var admin = MakeUser("Admin", "admin@ifce.edu.br", PapelUsuario.Administrador);
        db.Usuarios.AddRange(teacher1, teacher2, admin);
        await db.SaveChangesAsync();

        var service = new EventoService(db, clock);
        var created = await service.CreateAsync(teacher1.Id, new CreateEventRequestDto
        {
            Title = "Workshop de Redes",
            Description = "Prática de roteamento e switches no laboratório.",
            Category = "Workshop",
            Modality = "Presencial",
            StartDate = clock.UtcNow.AddDays(5),
            EndDate = clock.UtcNow.AddDays(5).AddHours(4),
            Workload = "4 horas",
            Location = "Lab 02",
            TotalSlots = 30
        });

        Func<Task> otherTeacherUpdate = () => service.UpdateAsync(
            Guid.Parse(created.Id),
            teacher2.Id,
            PapelUsuario.Professor,
            new UpdateEventRequestDto { Title = "Tentativa Indevida" });

        await otherTeacherUpdate.Should().ThrowAsync<ForbiddenException>();

        var adminUpdated = await service.UpdateAsync(
            Guid.Parse(created.Id),
            admin.Id,
            PapelUsuario.Administrador,
            new UpdateEventRequestDto { Title = "Workshop Atualizado pelo Admin" });

        adminUpdated.Title.Should().Be("Workshop Atualizado pelo Admin");
    }

    [Fact]
    public async Task PerformanceDashboard_ShouldIsolateTeachersAndAllowAdminFilter()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var teacher1 = MakeUser("Prof Um", "prof1@ifce.edu.br", PapelUsuario.Professor);
        var teacher2 = MakeUser("Prof Dois", "prof2@ifce.edu.br", PapelUsuario.Professor);
        var admin = MakeUser("Admin", "admin@ifce.edu.br", PapelUsuario.Administrador);
        var student1 = MakeUser("Aluno Um", "aluno1@aluno.ifce.edu.br", PapelUsuario.Aluno);
        var student2 = MakeUser("Aluno Dois", "aluno2@aluno.ifce.edu.br", PapelUsuario.Aluno);
        db.Usuarios.AddRange(teacher1, teacher2, admin, student1, student2);

        var event1 = await CreatePerformanceEventAsync(db, clock, teacher1.Id, "Workshop Professor Um", "Workshop");
        var event2 = await CreatePerformanceEventAsync(db, clock, teacher2.Id, "Seminário Professor Dois", "Seminário");

        db.Inscricoes.AddRange(
            new Inscricao
            {
                Id = Guid.NewGuid(), UsuarioId = student1.Id, EventoId = event1.Id,
                Status = StatusInscricao.Confirmado, StatusPresenca = StatusPresenca.Presente,
                CodigoTicket = "IFCE-PERF-1", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow
            },
            new Inscricao
            {
                Id = Guid.NewGuid(), UsuarioId = student2.Id, EventoId = event2.Id,
                Status = StatusInscricao.Confirmado, StatusPresenca = StatusPresenca.Pendente,
                CodigoTicket = "IFCE-PERF-2", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow
            });
        await db.SaveChangesAsync();

        var service = new EventoService(db, clock);

        var teacher1View = await service.GetPerformanceDashboardAsync(
            teacher1.Id,
            PapelUsuario.Professor,
            new PerformanceDashboardFilterQuery { OrganizerId = teacher2.Id });
        teacher1View.TotalEvents.Should().Be(1);
        teacher1View.Events.Should().ContainSingle();
        teacher1View.Events.Single().Id.Should().Be(event1.Id.ToString());
        teacher1View.AttendanceCount.Should().Be(1);

        var teacher2View = await service.GetPerformanceDashboardAsync(
            teacher2.Id,
            PapelUsuario.Professor,
            new PerformanceDashboardFilterQuery());
        teacher2View.TotalEvents.Should().Be(1);
        teacher2View.Events.Single().Id.Should().Be(event2.Id.ToString());
        teacher2View.AttendanceCount.Should().Be(0);

        var adminAll = await service.GetPerformanceDashboardAsync(
            admin.Id,
            PapelUsuario.Administrador,
            new PerformanceDashboardFilterQuery());
        adminAll.TotalEvents.Should().Be(2);

        var adminFiltered = await service.GetPerformanceDashboardAsync(
            admin.Id,
            PapelUsuario.Administrador,
            new PerformanceDashboardFilterQuery { OrganizerId = teacher2.Id });
        adminFiltered.TotalEvents.Should().Be(1);
        adminFiltered.Events.Single().Id.Should().Be(event2.Id.ToString());

        Func<Task> studentAccess = () => service.GetPerformanceDashboardAsync(
            student1.Id,
            PapelUsuario.Aluno,
            new PerformanceDashboardFilterQuery());
        await studentAccess.Should().ThrowAsync<ForbiddenException>();
    }

    private static async Task<Evento> CreatePerformanceEventAsync(
        SgeDbContext db,
        FixedClock clock,
        Guid organizerId,
        string title,
        string category)
    {
        var evento = new Evento
        {
            Id = Guid.NewGuid(),
            OrganizadorId = organizerId,
            Titulo = title,
            Descricao = $"Descrição de {title}",
            Categoria = category,
            Modalidade = ModalidadeEvento.Presencial,
            DataInicio = clock.UtcNow.AddDays(5),
            DataFim = clock.UtcNow.AddDays(5).AddHours(4),
            RotuloDiaMes = "10 JUL",
            CargaHoraria = "4 horas",
            CargaHorariaHoras = 4,
            Local = "Campus Cedro",
            TotalVagas = 30,
            VagasOcupadas = 0,
            Status = StatusEvento.Aberto,
            CriadoEm = clock.UtcNow,
            AtualizadoEm = clock.UtcNow
        };
        db.Eventos.Add(evento);
        await db.SaveChangesAsync();
        return evento;
    }

    [Fact]
    public async Task InscricaoService_RegisterAsync_ShouldEnforceCapacityAndAllowReenrollAfterCancel()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var tokenService = CreateTokenService(clock);
        var teacher = MakeUser("Prof", "prof@ifce.edu.br", PapelUsuario.Professor);
        var student1 = MakeUser("Aluno 1", "aluno1@aluno.ifce.edu.br", PapelUsuario.Aluno);
        var student2 = MakeUser("Aluno 2", "aluno2@aluno.ifce.edu.br", PapelUsuario.Aluno);
        db.Usuarios.AddRange(teacher, student1, student2);
        await db.SaveChangesAsync();

        var eventoService = new EventoService(db, clock);
        var ev = await eventoService.CreateAsync(teacher.Id, new CreateEventRequestDto
        {
            Title = "Oficina Exclusiva",
            Description = "Oficina com apenas uma vaga disponível.",
            Category = "Oficina",
            Modality = "Presencial",
            StartDate = clock.UtcNow.AddDays(3),
            Workload = "2 horas",
            Location = "Sala 10",
            TotalSlots = 1
        });
        var eventId = Guid.Parse(ev.Id);

        var inscricaoService = new InscricaoService(db, tokenService, clock);
        var reg1 = await inscricaoService.RegisterAsync(student1.Id, eventId);
        reg1.Status.Should().Be("confirmado");

        Func<Task> dup = () => inscricaoService.RegisterAsync(student1.Id, eventId);
        await dup.Should().ThrowAsync<ConflictException>();

        Func<Task> full = () => inscricaoService.RegisterAsync(student2.Id, eventId);
        await full.Should().ThrowAsync<BusinessRuleException>();

        await inscricaoService.CancelAsync(Guid.Parse(reg1.Id), student1.Id, PapelUsuario.Aluno);

        var reg2 = await inscricaoService.RegisterAsync(student2.Id, eventId);
        reg2.Status.Should().Be("confirmado");
    }

    [Fact]
    public async Task CertificadoService_ShouldRequireConfirmedPresenceAndBlockRevokedCertificates()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var tokenService = CreateTokenService(clock);
        var pdfGen = new CertificatePdfGenerator();
        var teacher = MakeUser("Prof", "prof@ifce.edu.br", PapelUsuario.Professor);
        var admin = MakeUser("Admin", "admin@ifce.edu.br", PapelUsuario.Administrador);
        var student = MakeUser("Aluno", "aluno@aluno.ifce.edu.br", PapelUsuario.Aluno);
        db.Usuarios.AddRange(teacher, admin, student);
        await db.SaveChangesAsync();

        var ev = new Evento
        {
            Id = Guid.NewGuid(),
            OrganizadorId = teacher.Id,
            Titulo = "Seminário de Software",
            Descricao = "Seminário completo de arquitetura.",
            Categoria = "Seminário",
            Modalidade = ModalidadeEvento.Online,
            DataInicio = clock.UtcNow.AddDays(1),
            DataFim = clock.UtcNow.AddDays(1).AddHours(6),
            RotuloDiaMes = "11 JUL",
            CargaHoraria = "6 horas",
            CargaHorariaHoras = 6,
            Local = "Google Meet",
            TotalVagas = 50,
            VagasOcupadas = 1,
            Status = StatusEvento.Aberto,
            CriadoEm = clock.UtcNow,
            AtualizadoEm = clock.UtcNow
        };
        var insc = new Inscricao
        {
            Id = Guid.NewGuid(),
            UsuarioId = student.Id,
            EventoId = ev.Id,
            Status = StatusInscricao.Confirmado,
            CodigoTicket = "IFCE-2026-TEST",
            StatusPresenca = StatusPresenca.Pendente,
            CriadoEm = clock.UtcNow,
            AtualizadoEm = clock.UtcNow
        };
        db.Eventos.Add(ev);
        db.Inscricoes.Add(insc);
        await db.SaveChangesAsync();

        var certService = new CertificadoService(db, tokenService, pdfGen, clock);

        // Cannot issue when presence is Pendente
        var noPresence = await certService.IssueCertificatesAsync(
            new IssueCertificatesRequestDto { EventId = ev.Id, AttendanceIds = new List<Guid> { insc.Id } },
            teacher.Id,
            PapelUsuario.Professor);
        noPresence.TotalIssued.Should().Be(0);

        // Confirm presence, then issue
        insc.StatusPresenca = StatusPresenca.Presente;
        insc.CheckInEm = clock.UtcNow;
        await db.SaveChangesAsync();

        var issued = await certService.IssueCertificatesAsync(
            new IssueCertificatesRequestDto { EventId = ev.Id },
            teacher.Id,
            PapelUsuario.Professor);
        issued.TotalIssued.Should().Be(1);
        var code = issued.IssuedCodes.Single();

        var validated = await certService.ValidateByCodeAsync(code);
        validated.Valid.Should().BeTrue();
        validated.ParticipantName.Should().Be("Aluno");

        var cert = await db.Certificados.SingleAsync();
        var (pdfBytes, _) = await certService.DownloadPdfAsync(cert.Id, student.Id, PapelUsuario.Aluno);
        System.Text.Encoding.ASCII.GetString(pdfBytes.Take(8).ToArray()).Should().StartWith("%PDF-1.4");
        var pdfText = System.Text.Encoding.ASCII.GetString(pdfBytes);
        pdfText.Should().Contain("/MediaBox [0 0 842 595]");
        pdfText.Should().Contain("(CERTIFICADO) Tj");
        pdfText.Should().Contain($"(CODIGO DE VALIDACAO: {code}) Tj");

        // Admin revokes certificate
        var emailMock = new Mock<IEmailService>();
        var auditMock = new Mock<IAuditService>();
        var adminService = new AdminService(db, tokenService, emailMock.Object, clock, auditMock.Object);
        await adminService.RevokeCertificateAsync(admin.Id, cert.Id, "Presença invalidada na auditoria.");

        Func<Task> validateRevoked = () => certService.ValidateByCodeAsync(code);
        await validateRevoked.Should().ThrowAsync<NotFoundException>();

        Func<Task> downloadRevoked = () => certService.DownloadPdfAsync(cert.Id, student.Id, PapelUsuario.Aluno);
        await downloadRevoked.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task EventoService_ShouldValidateAndPersistActivityDetails()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var teacher = MakeUser("Prof Atividades", "atividades@ifce.edu.br", PapelUsuario.Professor);
        db.Usuarios.Add(teacher);
        await db.SaveChangesAsync();

        var service = new EventoService(db, clock);
        var start = clock.UtcNow.AddDays(5);

        Func<Task> invalid = () => service.CreateAsync(teacher.Id, new CreateEventRequestDto
        {
            Title = "Evento com programação",
            Description = "Evento com atividades detalhadas.",
            Category = "Workshop",
            Modality = "Presencial",
            StartDate = start,
            EndDate = start.AddHours(8),
            Workload = "8 horas",
            Location = "Campus Cedro",
            TotalSlots = 50,
            Activities = new List<CreateActivityDto>
            {
                new()
                {
                    Title = "Oficina",
                    Type = "Oficina",
                    StartDate = start.AddHours(4),
                    EndDate = start.AddHours(3),
                    AvailableSlots = 20
                }
            }
        });
        await invalid.Should().ThrowAsync<BusinessRuleException>();

        var created = await service.CreateAsync(teacher.Id, new CreateEventRequestDto
        {
            Title = "Evento com programação válida",
            Description = "Evento com atividades detalhadas válidas.",
            Category = "Workshop",
            Modality = "Presencial",
            StartDate = start,
            EndDate = start.AddHours(8),
            Workload = "8 horas",
            Location = "Campus Cedro",
            TotalSlots = 50,
            Activities = new List<CreateActivityDto>
            {
                new()
                {
                    Title = "Palestra de abertura",
                    Description = "Apresentação institucional.",
                    Type = "Palestra",
                    StartDate = start.AddHours(1),
                    EndDate = start.AddHours(2),
                    Speaker = "Prof. Ricardo",
                    Location = "Auditório",
                    AvailableSlots = 40,
                    Order = 1
                }
            }
        });

        var stored = await db.Eventos.Include(e => e.Atividades).SingleAsync(e => e.Id == Guid.Parse(created.Id));
        var activity = stored.Atividades.Single();
        activity.Titulo.Should().Be("Palestra de abertura");
        activity.Tipo.Should().Be("Palestra");
        activity.VagasDisponiveis.Should().Be(40);
        activity.DataFim.Should().Be(start.AddHours(2).ToUniversalTime());
    }

    [Fact]
    public void PerformanceReportExporter_ShouldGenerateCsvAndXlsx()
    {
        var dashboard = new PerformanceDashboardDto
        {
            TotalEvents = 1,
            UpcomingEvents = 1,
            TotalRegistrations = 2,
            ConfirmedParticipants = 2,
            AttendanceCount = 1,
            AttendanceRate = 50m,
            OccupancyRate = 40m,
            Events = new List<EventPerformanceDto>
            {
                new()
                {
                    Id = Guid.NewGuid().ToString(),
                    Title = "Semana de Tecnologia",
                    Category = "Congresso",
                    Status = "Aberto",
                    StartDate = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero),
                    Location = "Campus Cedro",
                    TotalSlots = 50,
                    Registrations = 2,
                    ConfirmedParticipants = 2,
                    AttendanceCount = 1,
                    AttendanceRate = 50m,
                    OccupancyRate = 4m
                }
            }
        };

        var exporter = new PerformanceReportExporter();
        var csv = exporter.GenerateCsv(dashboard);
        var xlsx = exporter.GenerateXlsx(dashboard, "indicadores_institucionais_2026");

        Encoding.UTF8.GetString(csv).Should().Contain("Semana de Tecnologia");
        csv.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        xlsx.Take(4).Should().Equal(0x50, 0x4B, 0x03, 0x04);
    }

    [Fact]
    public async Task AdminService_ShouldProtectSelfAndLastAdminFromDemotionOrDeactivation()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var tokenService = CreateTokenService(clock);
        var emailMock = new Mock<IEmailService>();
        var auditMock = new Mock<IAuditService>();

        var admin1 = MakeUser("Admin Um", "admin1@ifce.edu.br", PapelUsuario.Administrador);
        var admin2 = MakeUser("Admin Dois", "admin2@ifce.edu.br", PapelUsuario.Administrador);
        var student = MakeUser("Aluno", "aluno@aluno.ifce.edu.br", PapelUsuario.Aluno);
        db.Usuarios.AddRange(admin1, admin2, student);
        await db.SaveChangesAsync();

        var sut = new AdminService(db, tokenService, emailMock.Object, clock, auditMock.Object);

        // Cannot demote or deactivate self
        Func<Task> selfDemote = () => sut.UpdateUserRoleAsync(admin1.Id, admin1.Id, "Professor");
        await selfDemote.Should().ThrowAsync<ConflictException>();

        Func<Task> selfDeactivate = () => sut.UpdateUserStatusAsync(admin1.Id, admin1.Id, false);
        await selfDeactivate.Should().ThrowAsync<ConflictException>();

        // Can demote admin2 while admin1 remains active
        var demoted = await sut.UpdateUserRoleAsync(admin1.Id, admin2.Id, "Professor");
        demoted.Role.Should().Be("Professor");

        // Promote student -> deactivate student -> re-promote admin2 -> demote admin1 -> now admin2 is last active admin
        await sut.UpdateUserRoleAsync(admin1.Id, student.Id, "Administrador");
        await sut.UpdateUserStatusAsync(admin1.Id, student.Id, false);
        await sut.UpdateUserRoleAsync(admin1.Id, admin2.Id, "Administrador");
        await sut.UpdateUserRoleAsync(admin2.Id, admin1.Id, "Professor");

        Func<Task> lastAdminDemote = () => sut.UpdateUserRoleAsync(admin1.Id, admin2.Id, "Aluno");
        await lastAdminDemote.Should().ThrowAsync<ConflictException>();

        auditMock.Verify(
            a => a.LogAsync(It.IsAny<Usuario?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
    }
}
