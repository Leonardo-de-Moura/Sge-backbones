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
    public async Task EventoService_CreateAsync_Enforces24HoursAnd15MinuteMinimum_AndKeepsOnlineLinkPrivate()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var teacher = MakeUser("Professora", "prof@example.org", PapelUsuario.Professor);
        db.Usuarios.Add(teacher);
        await db.SaveChangesAsync();
        var service = new EventoService(db, clock);

        var atLimit = await service.CreateAsync(teacher.Id, new CreateEventRequestDto
        {
            Title = "Encontro Online",
            Description = "Encontro acadêmico para visitantes externos.",
            Category = "Palestra",
            Modality = "Online",
            StartDate = clock.UtcNow.AddHours(24),
            EndDate = clock.UtcNow.AddHours(24).AddMinutes(15),
            Workload = "1 hora",
            Location = "Online",
            MeetingUrl = "https://meet.example.org/room",
            TotalSlots = 10
        });

        atLimit.MeetingUrl.Should().BeNull(); // Public event response never discloses private meeting links.
        var eventId = Guid.Parse(atLimit.Id);
        (await service.GetByIdAsync(eventId)).MeetingUrl.Should().BeNull();
        (await service.GetForManagementAsync(eventId, teacher.Id, PapelUsuario.Professor)).MeetingUrl
            .Should().Be("https://meet.example.org/room");

        var changedToInPerson = await service.UpdateAsync(eventId, teacher.Id, PapelUsuario.Professor,
            new UpdateEventRequestDto { Modality = "Presencial" });
        changedToInPerson.MeetingUrl.Should().BeNull();

        Func<Task> invalidMeetingLink = async () => await service.CreateAsync(teacher.Id, new CreateEventRequestDto
        {
            Title = "Online Sem HTTPS",
            Description = "Evento online com link de reunião inválido.",
            Category = "Palestra",
            Modality = "Online",
            StartDate = clock.UtcNow.AddDays(3),
            EndDate = clock.UtcNow.AddDays(3).AddMinutes(15),
            Workload = "1 hora",
            Location = "Online",
            MeetingUrl = "http://meet.example.org/room",
            TotalSlots = 10
        });
        await invalidMeetingLink.Should().ThrowAsync<BusinessRuleException>();

        Func<Task> tooSoon = async () => await service.CreateAsync(teacher.Id, new CreateEventRequestDto
        {
            Title = "Evento Muito Próximo",
            Description = "Evento acadêmico com prazo abaixo do permitido.",
            Category = "Palestra",
            Modality = "Presencial",
            StartDate = clock.UtcNow.AddHours(23).AddMinutes(59),
            EndDate = clock.UtcNow.AddHours(24),
            Workload = "1 hora",
            Location = "Campus",
            TotalSlots = 10
        });
        await tooSoon.Should().ThrowAsync<BusinessRuleException>();

        Func<Task> tooShort = async () => await service.CreateAsync(teacher.Id, new CreateEventRequestDto
        {
            Title = "Evento Curto",
            Description = "Evento acadêmico abaixo da duração mínima.",
            Category = "Palestra",
            Modality = "Presencial",
            StartDate = clock.UtcNow.AddDays(2),
            EndDate = clock.UtcNow.AddDays(2).AddMinutes(14),
            Workload = "1 hora",
            Location = "Campus",
            TotalSlots = 10
        });
        await tooShort.Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task AdminService_ShouldProtectRootAdministratorFromRoleAndStatusChanges()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var admin = MakeUser("Admin Comum", "admin@example.org", PapelUsuario.Administrador);
        var root = MakeUser("Raiz", "root@example.org", PapelUsuario.Administrador);
        root.AdministradorRaiz = true;
        db.Usuarios.AddRange(admin, root);
        await db.SaveChangesAsync();
        var audit = new Mock<IAuditService>();
        var email = new Mock<IEmailService>();
        var service = new AdminService(db, CreateTokenService(clock), email.Object, clock, audit.Object);

        await FluentActions.Invoking(() => service.UpdateUserRoleAsync(admin.Id, root.Id, "Aluno"))
            .Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Invoking(() => service.UpdateUserStatusAsync(admin.Id, root.Id, false))
            .Should().ThrowAsync<ForbiddenException>();
    }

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
    public async Task EventoService_UpdateAsync_NotifiesOnlyConfirmedUniqueRecipientsAndKeepsEditOnEmailFailure()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var teacher = MakeUser("Prof Responsável", "prof@ifce.edu.br", PapelUsuario.Professor);
        var confirmed = MakeUser("Participante", "participante@ifce.edu.br", PapelUsuario.Aluno);
        var duplicateEmail = MakeUser("Participante duplicado", "PARTICIPANTE@IFCE.EDU.BR", PapelUsuario.Aluno);
        var pending = MakeUser("Pendente", "pendente@ifce.edu.br", PapelUsuario.Aluno);
        var cancelled = MakeUser("Cancelado", "cancelado@ifce.edu.br", PapelUsuario.Aluno);
        var ev = new Evento
        {
            Id = Guid.NewGuid(), OrganizadorId = teacher.Id, Organizador = teacher,
            Titulo = "Encontro acadêmico", Descricao = "Descrição anterior", Categoria = "Seminário",
            Modalidade = ModalidadeEvento.Presencial, DataInicio = clock.UtcNow.AddDays(2),
            DataFim = clock.UtcNow.AddDays(2).AddHours(2), CargaHoraria = "2 horas", CargaHorariaHoras = 2,
            Local = "Auditório A", TotalVagas = 10, VagasOcupadas = 1, Status = StatusEvento.Aberto,
            CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow
        };
        db.Usuarios.AddRange(teacher, confirmed, duplicateEmail, pending, cancelled);
        db.Eventos.Add(ev);
        db.Inscricoes.AddRange(
            new Inscricao { Id = Guid.NewGuid(), UsuarioId = confirmed.Id, Usuario = confirmed, EventoId = ev.Id, Evento = ev, Status = StatusInscricao.Confirmado, CodigoTicket = "T1", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow },
            new Inscricao { Id = Guid.NewGuid(), UsuarioId = duplicateEmail.Id, Usuario = duplicateEmail, EventoId = ev.Id, Evento = ev, Status = StatusInscricao.Confirmado, CodigoTicket = "T2", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow },
            new Inscricao { Id = Guid.NewGuid(), UsuarioId = pending.Id, Usuario = pending, EventoId = ev.Id, Evento = ev, Status = StatusInscricao.Pendente, CodigoTicket = "T3", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow },
            new Inscricao { Id = Guid.NewGuid(), UsuarioId = cancelled.Id, Usuario = cancelled, EventoId = ev.Id, Evento = ev, Status = StatusInscricao.Cancelado, CodigoTicket = "T4", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow });
        await db.SaveChangesAsync();

        var email = new Mock<IEmailService>();
        email.Setup(x => x.SendEventUpdateAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<EventUpdateEmailDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Brevo indisponível"));
        var service = new EventoService(db, clock, email.Object);

        var updated = await service.UpdateAsync(ev.Id, teacher.Id, PapelUsuario.Professor,
            new UpdateEventRequestDto { Description = "Descrição atualizada" });

        updated.Description.Should().Be("Descrição atualizada");
        (await db.Eventos.AsNoTracking().SingleAsync(e => e.Id == ev.Id)).Descricao.Should().Be("Descrição atualizada");
        email.Verify(x => x.SendEventUpdateAsync(
            "participante@ifce.edu.br", "Participante",
            It.Is<EventUpdateEmailDto>(m => m.EventTitle == "Encontro acadêmico" &&
                m.OrganizerName == "Prof Responsável" && m.Changes.Any(c => c.Field == "Descrição" && c.PreviousValue == "Descrição anterior" && c.CurrentValue == "Descrição atualizada")),
            It.IsAny<CancellationToken>()), Times.Once);
        email.Verify(x => x.SendEventUpdateAsync(
            "pendente@ifce.edu.br", It.IsAny<string>(), It.IsAny<EventUpdateEmailDto>(), It.IsAny<CancellationToken>()), Times.Never);
        email.Verify(x => x.SendEventUpdateAsync(
            "cancelado@ifce.edu.br", It.IsAny<string>(), It.IsAny<EventUpdateEmailDto>(), It.IsAny<CancellationToken>()), Times.Never);

        await service.UpdateAsync(ev.Id, teacher.Id, PapelUsuario.Professor,
            new UpdateEventRequestDto { Description = "Descrição atualizada" });
        email.Verify(x => x.SendEventUpdateAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<EventUpdateEmailDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task EventoService_UpdateAsync_DoesNotNotifyWhenEventIsCancelled()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var teacher = MakeUser("Prof Responsável", "prof@ifce.edu.br", PapelUsuario.Professor);
        var student = MakeUser("Participante", "participante@ifce.edu.br", PapelUsuario.Aluno);
        var ev = new Evento
        {
            Id = Guid.NewGuid(), OrganizadorId = teacher.Id, Organizador = teacher,
            Titulo = "Encontro cancelado", Descricao = "Descrição", Categoria = "Seminário",
            Modalidade = ModalidadeEvento.Presencial, DataInicio = clock.UtcNow.AddDays(2),
            DataFim = clock.UtcNow.AddDays(2).AddHours(2), CargaHoraria = "2 horas", CargaHorariaHoras = 2,
            Local = "Auditório A", TotalVagas = 10, VagasOcupadas = 1, Status = StatusEvento.Cancelado,
            CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow
        };
        db.Usuarios.AddRange(teacher, student);
        db.Eventos.Add(ev);
        db.Inscricoes.Add(new Inscricao { Id = Guid.NewGuid(), UsuarioId = student.Id, Usuario = student, EventoId = ev.Id, Evento = ev, Status = StatusInscricao.Confirmado, CodigoTicket = "T1", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow });
        await db.SaveChangesAsync();

        var email = new Mock<IEmailService>();
        var service = new EventoService(db, clock, email.Object);
        await service.UpdateAsync(ev.Id, teacher.Id, PapelUsuario.Professor,
            new UpdateEventRequestDto { Description = "Descrição atualizada" });

        email.Verify(x => x.SendEventUpdateAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<EventUpdateEmailDto>(), It.IsAny<CancellationToken>()), Times.Never);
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

        var inscricaoService = new InscricaoService(db, tokenService, clock, new PostgresConstraintViolationDetector());
        var reg1 = await inscricaoService.RegisterAsync(student1.Id, eventId);
        reg1.Status.Should().Be("confirmado");
        (await db.Eventos.SingleAsync(e => e.Id == eventId)).VagasOcupadas.Should().Be(1);

        Func<Task> dup = () => inscricaoService.RegisterAsync(student1.Id, eventId);
        await dup.Should().ThrowAsync<ConflictException>();

        Func<Task> full = () => inscricaoService.RegisterAsync(student2.Id, eventId);
        await full.Should().ThrowAsync<BusinessRuleException>();

        await inscricaoService.CancelAsync(Guid.Parse(reg1.Id), student1.Id, PapelUsuario.Aluno);
        await inscricaoService.CancelAsync(Guid.Parse(reg1.Id), student1.Id, PapelUsuario.Aluno);
        (await db.Eventos.SingleAsync(e => e.Id == eventId)).VagasOcupadas.Should().Be(0);

        var reg2 = await inscricaoService.RegisterAsync(student2.Id, eventId);
        reg2.Status.Should().Be("confirmado");
        (await db.Eventos.SingleAsync(e => e.Id == eventId)).VagasOcupadas.Should().Be(1);

        var pending = new Inscricao
        {
            Id = Guid.NewGuid(), UsuarioId = student1.Id, EventoId = eventId,
            Status = StatusInscricao.Pendente, CodigoTicket = "PENDING-TEST",
            CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow
        };
        db.Inscricoes.Add(pending);
        await db.SaveChangesAsync();
        await inscricaoService.CancelAsync(pending.Id, student1.Id, PapelUsuario.Aluno);
        (await db.Eventos.SingleAsync(e => e.Id == eventId)).VagasOcupadas.Should().Be(1);
    }

    [Fact]
    public async Task InscricaoService_GetMyParticipationsAsync_ShouldReturnOnlyEligibleHistoryWithPagination()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var student = MakeUser("Participante", "history@example.org", PapelUsuario.Aluno);
        var teacher = MakeUser("Docente", "teacher-history@example.org", PapelUsuario.Professor);
        Evento MakeEvent(string title, StatusEvento status = StatusEvento.Encerrado) => new()
        {
            Id = Guid.NewGuid(), OrganizadorId = teacher.Id, Organizador = teacher,
            Titulo = title, Descricao = "Descrição longa para evento histórico e teste.", Categoria = "Palestra",
            Modalidade = ModalidadeEvento.Presencial, DataInicio = clock.UtcNow.AddDays(-2),
            DataFim = clock.UtcNow.AddDays(-1), CargaHoraria = "2 horas", CargaHorariaHoras = 2,
            Local = "Campus", TotalVagas = 10, Status = status,
            CriadoEm = clock.UtcNow.AddDays(-3), AtualizadoEm = clock.UtcNow.AddDays(-3)
        };

        var approvedEvent = MakeEvent("Evento aprovado");
        var pendingEvent = MakeEvent("Evento aguardando");
        var cancelledEvent = MakeEvent("Evento cancelado", StatusEvento.Cancelado);
        var futureCheckInEvent = MakeEvent("Check-in inválido no futuro");
        db.Usuarios.AddRange(student, teacher);
        db.Eventos.AddRange(approvedEvent, pendingEvent, cancelledEvent, futureCheckInEvent);
        db.Inscricoes.AddRange(
            new Inscricao { Id = Guid.NewGuid(), UsuarioId = student.Id, EventoId = approvedEvent.Id, Status = StatusInscricao.Confirmado, StatusPresenca = StatusPresenca.Presente, CheckInEm = clock.UtcNow.AddDays(-2), CodigoTicket = "H1", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow },
            new Inscricao { Id = Guid.NewGuid(), UsuarioId = student.Id, EventoId = pendingEvent.Id, Status = StatusInscricao.Confirmado, StatusPresenca = StatusPresenca.Pendente, CheckInEm = clock.UtcNow.AddDays(-2), CodigoTicket = "H2", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow },
            new Inscricao { Id = Guid.NewGuid(), UsuarioId = student.Id, EventoId = cancelledEvent.Id, Status = StatusInscricao.Confirmado, StatusPresenca = StatusPresenca.Presente, CheckInEm = clock.UtcNow.AddDays(-2), CodigoTicket = "H3", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow },
            new Inscricao { Id = Guid.NewGuid(), UsuarioId = student.Id, EventoId = futureCheckInEvent.Id, Status = StatusInscricao.Confirmado, StatusPresenca = StatusPresenca.Presente, CheckInEm = clock.UtcNow.AddMinutes(1), CodigoTicket = "H4", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow },
            new Inscricao { Id = Guid.NewGuid(), UsuarioId = Guid.NewGuid(), EventoId = approvedEvent.Id, Status = StatusInscricao.Confirmado, StatusPresenca = StatusPresenca.Presente, CheckInEm = clock.UtcNow.AddDays(-2), CodigoTicket = "H5", CriadoEm = clock.UtcNow, AtualizadoEm = clock.UtcNow });
        await db.SaveChangesAsync();

        var service = new InscricaoService(db, CreateTokenService(clock), clock, new PostgresConstraintViolationDetector());
        var firstPage = await service.GetMyParticipationsAsync(student.Id, page: 1, pageSize: 1);
        var secondPage = await service.GetMyParticipationsAsync(student.Id, page: 2, pageSize: 1);

        firstPage.Total.Should().Be(2);
        firstPage.Items.Should().ContainSingle();
        secondPage.Items.Should().ContainSingle();
        firstPage.Items.Single().EventId.Should().NotBe(secondPage.Items.Single().EventId);
        new[] { firstPage.Items.Single(), secondPage.Items.Single() }
            .Should().Contain(i => i.AttendanceStatus == "aguardando_validacao");
        new[] { firstPage.Items.Single(), secondPage.Items.Single() }
            .Should().Contain(i => i.AttendanceStatus == "presente_aprovada");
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
            DataInicio = clock.UtcNow.AddHours(-2),
            DataFim = clock.UtcNow.AddHours(1),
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

        Func<Task> issueBeforeEventEnd = () => certService.IssueCertificatesAsync(
            new IssueCertificatesRequestDto { EventId = ev.Id }, teacher.Id, PapelUsuario.Professor);
        await issueBeforeEventEnd.Should().ThrowAsync<ConflictException>();
        (await db.Certificados.CountAsync()).Should().Be(0);

        // The exact end instant is eligible because the policy is DataFim <= clock.UtcNow.
        ev = await db.Eventos.SingleAsync(e => e.Id == ev.Id);
        ev.DataFim = clock.UtcNow;
        await db.SaveChangesAsync();
        insc = await db.Inscricoes.SingleAsync(i => i.Id == insc.Id);

        // Cannot issue when presence is Pendente
        var noPresence = await certService.IssueCertificatesAsync(
            new IssueCertificatesRequestDto { EventId = ev.Id, AttendanceIds = new List<Guid> { insc.Id } },
            teacher.Id,
            PapelUsuario.Professor);
        noPresence.TotalIssued.Should().Be(0);

        insc.Status = StatusInscricao.Pendente;
        insc.StatusPresenca = StatusPresenca.Presente;
        insc.CheckInEm = clock.UtcNow;
        await db.SaveChangesAsync();
        var pendingRegistration = await certService.IssueCertificatesAsync(
            new IssueCertificatesRequestDto { EventId = ev.Id }, teacher.Id, PapelUsuario.Professor);
        pendingRegistration.TotalIssued.Should().Be(0);

        insc.Status = StatusInscricao.Cancelado;
        await db.SaveChangesAsync();
        var cancelledRegistration = await certService.IssueCertificatesAsync(
            new IssueCertificatesRequestDto { EventId = ev.Id }, teacher.Id, PapelUsuario.Professor);
        cancelledRegistration.TotalIssued.Should().Be(0);

        // Confirm presence, then issue
        insc.Status = StatusInscricao.Confirmado;
        insc.StatusPresenca = StatusPresenca.Presente;
        insc.CheckInEm = clock.UtcNow.AddMinutes(1);
        await db.SaveChangesAsync();

        Func<Task> issueWithFutureCheckIn = () => certService.IssueCertificatesAsync(
            new IssueCertificatesRequestDto { EventId = ev.Id }, teacher.Id, PapelUsuario.Professor);
        await issueWithFutureCheckIn.Should().ThrowAsync<ConflictException>();
        (await db.Certificados.CountAsync()).Should().Be(0);

        insc = await db.Inscricoes.SingleAsync(i => i.Id == insc.Id);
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

        ev = await db.Eventos.SingleAsync(e => e.Id == ev.Id);
        ev.DataFim = clock.UtcNow.AddMinutes(1);
        await db.SaveChangesAsync();
        Func<Task> reissueBeforeEventEnd = () => adminService.ReissueCertificateAsync(admin.Id, cert.Id);
        await reissueBeforeEventEnd.Should().ThrowAsync<ConflictException>();
        (await db.Certificados.AsNoTracking().SingleAsync()).Status.Should().Be(StatusCertificado.Revogado);

        ev = await db.Eventos.SingleAsync(e => e.Id == ev.Id);
        ev.DataFim = clock.UtcNow;
        await db.SaveChangesAsync();
        var reissuedAfterEventEnd = await adminService.ReissueCertificateAsync(admin.Id, cert.Id);
        reissuedAfterEventEnd.Status.Should().Be("Valido");
        await adminService.RevokeCertificateAsync(admin.Id, cert.Id, "Preparação dos testes de inelegibilidade.");

        // A revoked certificate cannot be reissued after registration eligibility is lost.
        insc = await db.Inscricoes.SingleAsync(i => i.Id == insc.Id);
        insc.Status = StatusInscricao.Cancelado;
        await db.SaveChangesAsync();
        Func<Task> reissueCancelled = () => adminService.ReissueCertificateAsync(admin.Id, cert.Id);
        await reissueCancelled.Should().ThrowAsync<ConflictException>();
        (await db.Certificados.AsNoTracking().SingleAsync()).Status.Should().Be(StatusCertificado.Revogado);

        var currentRegistration = await db.Inscricoes.SingleAsync(i => i.Id == insc.Id);
        currentRegistration.Status = StatusInscricao.Confirmado;
        currentRegistration.StatusPresenca = StatusPresenca.Ausente;
        currentRegistration.CheckInEm = null;
        await db.SaveChangesAsync();
        Func<Task> reissueWithoutPresence = () => adminService.ReissueCertificateAsync(admin.Id, cert.Id);
        await reissueWithoutPresence.Should().ThrowAsync<ConflictException>();

        currentRegistration = await db.Inscricoes.SingleAsync(i => i.Id == insc.Id);
        currentRegistration.StatusPresenca = StatusPresenca.Presente;
        currentRegistration.CheckInEm = clock.UtcNow.AddMinutes(1);
        await db.SaveChangesAsync();
        Func<Task> reissueWithFutureCheckIn = () => adminService.ReissueCertificateAsync(admin.Id, cert.Id);
        await reissueWithFutureCheckIn.Should().ThrowAsync<ConflictException>();

        currentRegistration = await db.Inscricoes.SingleAsync(i => i.Id == insc.Id);
        currentRegistration.CheckInEm = clock.UtcNow;
        var cancelledEvent = await db.Eventos.SingleAsync(e => e.Id == ev.Id);
        cancelledEvent.Status = StatusEvento.Cancelado;
        await db.SaveChangesAsync();
        Func<Task> reissueCancelledEvent = () => adminService.ReissueCertificateAsync(admin.Id, cert.Id);
        await reissueCancelledEvent.Should().ThrowAsync<ConflictException>();
        Func<Task> issueForCancelledEvent = () => certService.IssueCertificatesAsync(
            new IssueCertificatesRequestDto { EventId = ev.Id }, teacher.Id, PapelUsuario.Professor);
        await issueForCancelledEvent.Should().ThrowAsync<ConflictException>();
        (await db.Certificados.AsNoTracking().SingleAsync()).Status.Should().Be(StatusCertificado.Revogado);

        Func<Task> validateRevoked = () => certService.ValidateByCodeAsync(code);
        await validateRevoked.Should().ThrowAsync<NotFoundException>();

        Func<Task> downloadRevoked = () => certService.DownloadPdfAsync(cert.Id, student.Id, PapelUsuario.Aluno);
        await downloadRevoked.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task PresencaService_ShouldCaptureQrDuringEventAndRequireTeacherApprovalAfterEnd()
    {
        await using var db = CreateDb();
        var clock = new FixedClock();
        var teacher = MakeUser("Prof Presença", "presenca@ifce.edu.br", PapelUsuario.Professor);
        var otherTeacher = MakeUser("Outro Professor", "outro@ifce.edu.br", PapelUsuario.Professor);
        var admin = MakeUser("Admin", "admin.presenca@ifce.edu.br", PapelUsuario.Administrador);
        var student = MakeUser("Aluno Presença", "presenca.aluno@aluno.ifce.edu.br", PapelUsuario.Aluno);
        var secondStudent = MakeUser("Segundo Aluno", "segundo.aluno@aluno.ifce.edu.br", PapelUsuario.Aluno);
        var pendingStudent = MakeUser("Aluno Pendente", "pendente.aluno@aluno.ifce.edu.br", PapelUsuario.Aluno);
        var evento = new Evento
        {
            Id = Guid.NewGuid(), OrganizadorId = teacher.Id,
            Titulo = "Evento com check-in aberto", Descricao = "Captura de presença durante o evento.",
            Categoria = "Workshop", Modalidade = ModalidadeEvento.Presencial,
            DataInicio = clock.UtcNow.AddHours(-2), DataFim = clock.UtcNow.AddHours(1),
            CargaHoraria = "2 horas", CargaHorariaHoras = 2, Local = "Campus Cedro",
            TotalVagas = 10, VagasOcupadas = 2, Status = StatusEvento.Aberto,
            CriadoEm = clock.UtcNow.AddDays(-1), AtualizadoEm = clock.UtcNow
        };
        var inscricao = new Inscricao
        {
            Id = Guid.NewGuid(), UsuarioId = student.Id, EventoId = evento.Id,
            Status = StatusInscricao.Confirmado, CodigoTicket = "IFCE-ATTENDANCE-TEST",
            StatusPresenca = StatusPresenca.Pendente, CriadoEm = clock.UtcNow.AddDays(-1), AtualizadoEm = clock.UtcNow
        };
        var pendingRegistration = new Inscricao
        {
            Id = Guid.NewGuid(), UsuarioId = pendingStudent.Id, EventoId = evento.Id,
            Status = StatusInscricao.Pendente, CodigoTicket = "IFCE-ATTENDANCE-PENDING",
            StatusPresenca = StatusPresenca.Pendente, CriadoEm = clock.UtcNow.AddDays(-1), AtualizadoEm = clock.UtcNow
        };
        var secondRegistration = new Inscricao
        {
            Id = Guid.NewGuid(), UsuarioId = secondStudent.Id, EventoId = evento.Id,
            Status = StatusInscricao.Confirmado, CodigoTicket = "IFCE-ATTENDANCE-SECOND",
            StatusPresenca = StatusPresenca.Pendente, CriadoEm = clock.UtcNow.AddDays(-1), AtualizadoEm = clock.UtcNow
        };
        db.Usuarios.AddRange(teacher, otherTeacher, admin, student, secondStudent, pendingStudent);
        db.Eventos.Add(evento);
        db.Inscricoes.AddRange(inscricao, secondRegistration, pendingRegistration);
        db.QrCodesEvento.Add(new QrCodeEvento
        {
            Id = Guid.NewGuid(), EventoId = evento.Id, CriadoPorId = teacher.Id,
            Token = "active-qr-during-event", Ativo = true,
            CriadoEm = clock.UtcNow.AddHours(-2), ExpiraEm = clock.UtcNow.AddHours(2)
        });
        await db.SaveChangesAsync();

        var service = new PresencaService(db, CreateTokenService(clock), clock);
        var checkIn = () => service.CheckInWithQrCodeAsync(student.Id, new QrCheckInRequestDto
        {
            Token = "active-qr-during-event", Name = student.Nome, Email = student.Email
        });

        clock.UtcNow = evento.DataInicio.AddMinutes(-1);
        Func<Task> beforeWindow = async () => await checkIn();
        await beforeWindow.Should().ThrowAsync<BusinessRuleException>();

        clock.UtcNow = evento.DataInicio.AddMinutes(1);
        var captured = await checkIn();
        captured.Status.Should().Be("aguardando_aprovacao");
        captured.AlreadyRegistered.Should().BeFalse();
        var duplicate = await checkIn();
        duplicate.AlreadyRegistered.Should().BeTrue();
        duplicate.Status.Should().Be("aguardando_aprovacao");
        var secondCheckIn = await service.CheckInWithQrCodeAsync(secondStudent.Id, new QrCheckInRequestDto
        {
            Token = "active-qr-during-event", Name = secondStudent.Nome, Email = secondStudent.Email
        });
        secondCheckIn.Status.Should().Be("aguardando_aprovacao");

        Func<Task> pendingCheckIn = () => service.CheckInWithQrCodeAsync(pendingStudent.Id, new QrCheckInRequestDto
        {
            Token = "active-qr-during-event", Name = pendingStudent.Nome, Email = pendingStudent.Email
        });
        await pendingCheckIn.Should().ThrowAsync<ForbiddenException>();

        Func<Task> manualBeforeEnd = () => service.UpdateAttendanceAsync(
            inscricao.Id, teacher.Id, PapelUsuario.Professor, "presente");
        await manualBeforeEnd.Should().ThrowAsync<BusinessRuleException>();
        Func<Task> bulkBeforeEnd = () => service.BulkUpdateAttendanceAsync(new BulkAttendanceRequestDto
        {
            EventId = evento.Id,
            Attendances = new List<BulkAttendanceItemDto> { new() { Id = inscricao.Id, Status = "presente" } }
        }, teacher.Id, PapelUsuario.Professor);
        await bulkBeforeEnd.Should().ThrowAsync<BusinessRuleException>();

        var savedBeforeApproval = await db.Inscricoes.AsNoTracking().SingleAsync(i => i.Id == inscricao.Id);
        savedBeforeApproval.StatusPresenca.Should().Be(StatusPresenca.Pendente);
        savedBeforeApproval.CheckInEm.Should().Be(clock.UtcNow);

        var certificateService = new CertificadoService(
            db, CreateTokenService(clock), Mock.Of<ICertificatePdfGenerator>(), clock);
        clock.UtcNow = evento.DataFim;
        Func<Task> checkInAfterEnd = async () => await checkIn();
        await checkInAfterEnd.Should().ThrowAsync<BusinessRuleException>();
        var notIssuedFromProvisionalPresence = await certificateService.IssueCertificatesAsync(
            new IssueCertificatesRequestDto { EventId = evento.Id }, teacher.Id, PapelUsuario.Professor);
        notIssuedFromProvisionalPresence.TotalIssued.Should().Be(0);

        Func<Task> wrongTeacherApproval = () => service.UpdateAttendanceAsync(
            inscricao.Id, otherTeacher.Id, PapelUsuario.Professor, "presente");
        await wrongTeacherApproval.Should().ThrowAsync<ForbiddenException>();

        await service.BulkUpdateAttendanceAsync(new BulkAttendanceRequestDto
        {
            EventId = evento.Id,
            Attendances = new List<BulkAttendanceItemDto>
            {
                new() { Id = inscricao.Id, Status = "ausente" },
                new() { Id = secondRegistration.Id, Status = "presente" }
            }
        }, teacher.Id, PapelUsuario.Professor);
        var rejected = await db.Inscricoes.AsNoTracking().SingleAsync(i => i.Id == inscricao.Id);
        rejected.StatusPresenca.Should().Be(StatusPresenca.Ausente);
        rejected.CheckInEm.Should().Be(captured.CheckedInAt);
        (await db.Inscricoes.AsNoTracking().SingleAsync(i => i.Id == secondRegistration.Id))
            .StatusPresenca.Should().Be(StatusPresenca.Presente);

        var approved = await service.UpdateAttendanceAsync(
            inscricao.Id, admin.Id, PapelUsuario.Administrador, "presente");
        approved.Status.Should().Be("presente");
        approved.CheckInAt.Should().Be(captured.CheckedInAt);
        var issued = await certificateService.IssueCertificatesAsync(
            new IssueCertificatesRequestDto { EventId = evento.Id }, teacher.Id, PapelUsuario.Professor);
        issued.TotalIssued.Should().Be(2);

        var adminService = new AdminService(db, CreateTokenService(clock), Mock.Of<IEmailService>(), clock, Mock.Of<IAuditService>());
        var certificate = await db.Certificados.SingleAsync(c => c.InscricaoId == inscricao.Id);
        await adminService.RevokeCertificateAsync(admin.Id, certificate.Id, "Teste de elegibilidade pós-aprovação.");
        inscricao = await db.Inscricoes.SingleAsync(i => i.Id == inscricao.Id);
        inscricao.StatusPresenca = StatusPresenca.Pendente;
        await db.SaveChangesAsync();
        Func<Task> reissueWithoutApproval = () => adminService.ReissueCertificateAsync(admin.Id, certificate.Id);
        await reissueWithoutApproval.Should().ThrowAsync<ConflictException>();

        evento = await db.Eventos.SingleAsync(e => e.Id == evento.Id);
        evento.Status = StatusEvento.Cancelado;
        clock.UtcNow = evento.DataInicio.AddMinutes(5);
        await db.SaveChangesAsync();
        Func<Task> checkInAfterEvent = async () => await checkIn();
        await checkInAfterEvent.Should().ThrowAsync<BusinessRuleException>();
        Func<Task> issueCancelled = () => certificateService.IssueCertificatesAsync(
            new IssueCertificatesRequestDto { EventId = evento.Id }, teacher.Id, PapelUsuario.Professor);
        await issueCancelled.Should().ThrowAsync<ConflictException>();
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
            TotalRegistrations = 3,
            ConfirmedParticipants = 2,
            PendingRegistrations = 1,
            AttendanceCount = 1,
            AttendanceRate = 50m,
            OccupancyRate = 40m,
            Events = new List<EventPerformanceDto>
            {
                new()
                {
                    Id = Guid.NewGuid().ToString(),
                    Title = "Semana de Tecnologia",
                    OrganizerName = "Prof. Carlos Lima",
                    Category = "Congresso",
                    Status = "Aberto",
                    StartDate = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero),
                    Location = "Campus Cedro",
                    TotalSlots = 50,
                    Registrations = 2,
                    ConfirmedParticipants = 2,
                    PendingRegistrations = 0,
                    AttendanceCount = 1,
                    AttendanceRate = 50m,
                    OccupancyRate = 4m
                },
                new()
                {
                    Id = Guid.NewGuid().ToString(),
                    Title = "Evento Cancelado",
                    OrganizerName = "Prof. Ana Souza",
                    Category = "Congresso",
                    Status = "Cancelado",
                    StartDate = new DateTimeOffset(2026, 11, 10, 8, 0, 0, TimeSpan.Zero),
                    Location = "Campus Cedro",
                    TotalSlots = 10,
                    Registrations = 2,
                    ConfirmedParticipants = 1,
                    PendingRegistrations = 1,
                    OccupancyRate = 0m
                }
            }
        };

        var exporter = new PerformanceReportExporter();
        var csv = exporter.GenerateCsv(dashboard);
        var xlsx = exporter.GenerateXlsx(dashboard, "indicadores_institucionais_2026");

        Encoding.UTF8.GetString(csv).Should().Contain("Semana de Tecnologia");
        Encoding.UTF8.GetString(csv).Should().Contain("Professor responsável").And.Contain("Prof. Carlos Lima");
        Encoding.UTF8.GetString(csv).Should().Contain("Pendentes");
        Encoding.UTF8.GetString(csv).Should().Contain("Histórica");
        csv.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        xlsx.Take(4).Should().Equal(0x50, 0x4B, 0x03, 0x04);
    }

    [Fact]
    public void TicketLengthMigration_Down_ShouldGuardLongTicketsBeforeAlteringColumn()
    {
        var migration = new Sge.Infrastructure.Persistence.Migrations.IncreaseTicketCodeLength();
        var builder = new Microsoft.EntityFrameworkCore.Migrations.MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        var down = typeof(Sge.Infrastructure.Persistence.Migrations.IncreaseTicketCodeLength)
            .GetMethod("Down", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

        down.Invoke(migration, new object[] { builder });

        builder.Operations.Should().HaveCount(2);
        builder.Operations[0].Should().BeOfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>();
        ((Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation)builder.Operations[0])
            .Sql.Should().Contain("length(codigo_ticket) > 40").And.Contain("RAISE EXCEPTION");
        builder.Operations[1].Should().BeOfType<Microsoft.EntityFrameworkCore.Migrations.Operations.AlterColumnOperation>();
    }

    [Fact]
    public void PostgresConstraintDetector_ShouldMatchSqlStateAndExactConstraintName()
    {
        var detector = new PostgresConstraintViolationDetector();
        var duplicateActive = new Npgsql.PostgresException(
            "duplicate key", "ERROR", "ERROR", "23505", constraintName: "ux_inscricoes_usuario_evento_ativa");
        var duplicateTicket = new Npgsql.PostgresException(
            "duplicate key", "ERROR", "ERROR", "23505", constraintName: "ux_inscricoes_ticket");
        var checkViolation = new Npgsql.PostgresException(
            "check failed", "ERROR", "ERROR", "23514", constraintName: "ux_inscricoes_usuario_evento_ativa");

        detector.IsViolation(new DbUpdateException("save failed", duplicateActive), "ux_inscricoes_usuario_evento_ativa").Should().BeTrue();
        detector.IsViolation(new DbUpdateException("save failed", duplicateTicket), "ux_inscricoes_usuario_evento_ativa").Should().BeFalse();
        detector.IsViolation(new DbUpdateException("save failed", checkViolation), "ux_inscricoes_usuario_evento_ativa").Should().BeFalse();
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
        admin1.Siape = "1842910";
        var admin2 = MakeUser("Admin Dois", "admin2@ifce.edu.br", PapelUsuario.Administrador);
        admin2.Siape = "1842911";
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
