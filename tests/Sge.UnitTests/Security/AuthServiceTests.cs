using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Sge.Application.Abstractions;
using Sge.Application.Common;
using Sge.Application.DTOs;
using Sge.Application.Services;
using Sge.Domain.Entities;
using Sge.Domain.Enums;
using Sge.Domain.Exceptions;
using Sge.Infrastructure.Persistence;
using Sge.Infrastructure.Security;
using Xunit;

namespace Sge.UnitTests.Security;

public sealed class AuthServiceTests
{
    private sealed class MutableClock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    }

    private static (AuthService Service, SgeDbContext Db, Mock<IEmailService> EmailMock, MutableClock Clock, List<string> CapturedTokens) CreateSut()
    {
        var options = new DbContextOptionsBuilder<SgeDbContext>()
            .UseInMemoryDatabase($"sge-unit-auth-{Guid.NewGuid()}")
            .Options;
        var db = new SgeDbContext(options);
        var clock = new MutableClock();
        var hasher = new BcryptPasswordHasher();
        var tokenService = new TokenService(Options.Create(new JwtSettings
        {
            Secret = "unit-test-secret-key-with-more-than-32-chars!!",
            Issuer = "sge-backbone-test",
            Audience = "sge-ifce-test",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        }), clock);

        var capturedTokens = new List<string>();
        var emailMock = new Mock<IEmailService>();
        emailMock
            .Setup(e => e.SendEmailConfirmationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, string, CancellationToken>((_, _, tok, _) => capturedTokens.Add(tok))
            .Returns(Task.CompletedTask);
        emailMock
            .Setup(e => e.SendPasswordResetAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, string, CancellationToken>((_, _, tok, _) => capturedTokens.Add(tok))
            .Returns(Task.CompletedTask);

        var auditMock = new Mock<IAuditService>();
        auditMock
            .Setup(a => a.LogAsync(It.IsAny<Usuario?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var service = new AuthService(
            db,
            hasher,
            tokenService,
            emailMock.Object,
            clock,
            auditMock.Object,
            NullLogger<AuthService>.Instance);

        return (service, db, emailMock, clock, capturedTokens);
    }

    [Fact]
    public async Task RegisterStudentAsync_ShouldAllowAnExternalStudentWithoutMatricula()
    {
        var (sut, db, _, _, _) = CreateSut();

        var created = await sut.RegisterStudentAsync(new RegisterStudentRequestDto
        {
            Name = "Visitante Externo",
            Email = "visitante@example.org",
            Matricula = null,
            Password = "TestUser@2026!",
            ConfirmPassword = "TestUser@2026!"
        }, autoConfirmEmail: true);

        created.Matricula.Should().BeNull();
        (await db.Usuarios.SingleAsync()).Matricula.Should().BeNull();
    }

    [Fact]
    public async Task RegisterStudentAsync_ShouldHashPasswordWithBcryptAndStoreHashedConfirmationToken()
    {
        var (sut, db, emailMock, _, tokens) = CreateSut();

        var result = await sut.RegisterStudentAsync(new RegisterStudentRequestDto
        {
            Name = "Ana Beatriz Souza",
            Email = "ANA.SOUZA@ALUNO.IFCE.EDU.BR ",
            Matricula = "20261001001",
            Password = "TestUser@2026!",
            ConfirmPassword = "TestUser@2026!"
        });

        result.Role.Should().Be("Aluno");
        result.Email.Should().Be("ana.souza@aluno.ifce.edu.br");
        result.EmailConfirmed.Should().BeFalse();

        var savedUser = await db.Usuarios.SingleAsync();
        savedUser.SenhaHash.Should().StartWith("$2");
        savedUser.SenhaHash.Should().NotContain("TestUser@2026!");

        tokens.Should().ContainSingle();
        var tokenRecord = await db.TokensEmail.SingleAsync();
        tokenRecord.TokenHash.Should().NotBe(tokens[0]);
        emailMock.Verify(
            e => e.SendEmailConfirmationAsync("ana.souza@aluno.ifce.edu.br", "Ana Beatriz Souza", tokens[0], It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RegisterStudentAsync_ShouldAutoConfirmOnlyWhenExplicitlyRequested()
    {
        var (sut, db, emailMock, _, tokens) = CreateSut();

        var result = await sut.RegisterStudentAsync(new RegisterStudentRequestDto
        {
            Name = "Aluno Local",
            Email = "local@aluno.ifce.edu.br",
            Matricula = "20261001009",
            Password = "TestUser@2026!",
            ConfirmPassword = "TestUser@2026!"
        }, autoConfirmEmail: true);

        result.EmailConfirmed.Should().BeTrue();
        (await db.TokensEmail.CountAsync()).Should().Be(0);
        tokens.Should().BeEmpty();
        emailMock.Verify(
            e => e.SendEmailConfirmationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);

        var session = await sut.LoginAsync(new LoginRequestDto
        {
            Email = "local@aluno.ifce.edu.br",
            Password = "TestUser@2026!"
        }, new RequestMetadata());
        session.Token.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task LoginAsync_ShouldThrowForbidden_WhenEmailIsNotConfirmed()
    {
        var (sut, _, _, _, _) = CreateSut();

        await sut.RegisterStudentAsync(new RegisterStudentRequestDto
        {
            Name = "Aluno Pendente",
            Email = "pendente@aluno.ifce.edu.br",
            Matricula = "20261001002",
            Password = "TestUser@2026!",
            ConfirmPassword = "TestUser@2026!"
        });

        Func<Task> act = () => sut.LoginAsync(new LoginRequestDto
        {
            Email = "pendente@aluno.ifce.edu.br",
            Password = "TestUser@2026!"
        }, new RequestMetadata());

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task LoginAsync_ShouldRejectCredentialsFromAnotherPortal()
    {
        var (sut, _, _, _, tokens) = CreateSut();

        await sut.RegisterStudentAsync(new RegisterStudentRequestDto
        {
            Name = "Aluno Portal",
            Email = "portal@aluno.ifce.edu.br",
            Matricula = "20261001010",
            Password = "TestUser@2026!",
            ConfirmPassword = "TestUser@2026!"
        });
        await sut.ConfirmEmailAsync(tokens[0]);

        Func<Task> act = () => sut.LoginAsync(new LoginRequestDto
        {
            Email = "portal@aluno.ifce.edu.br",
            Password = "TestUser@2026!",
            PortalRole = "Administrador"
        }, new RequestMetadata());

        await act.Should()
            .ThrowAsync<ForbiddenException>()
            .WithMessage("Esta conta não possui acesso ao portal selecionado.");
    }

    [Fact]
    public async Task LoginAsync_ShouldLockAccountAfterFiveFailedAttempts()
    {
        var (sut, db, _, _, tokens) = CreateSut();

        await sut.RegisterStudentAsync(new RegisterStudentRequestDto
        {
            Name = "Aluno Bloqueio",
            Email = "bloqueio@aluno.ifce.edu.br",
            Matricula = "20261001003",
            Password = "TestUser@2026!",
            ConfirmPassword = "TestUser@2026!"
        });
        await sut.ConfirmEmailAsync(tokens[0]);

        for (var i = 0; i < 5; i++)
        {
            Func<Task> wrong = () => sut.LoginAsync(new LoginRequestDto
            {
                Email = "bloqueio@aluno.ifce.edu.br",
                Password = "WrongPassword@99"
            }, new RequestMetadata());
            await wrong.Should().ThrowAsync<UnauthorizedException>();
        }

        var user = await db.Usuarios.SingleAsync();
        user.TentativasFalhas.Should().Be(5);
        user.BloqueadoAte.Should().NotBeNull();

        Func<Task> locked = () => sut.LoginAsync(new LoginRequestDto
        {
            Email = "bloqueio@aluno.ifce.edu.br",
            Password = "TestUser@2026!"
        }, new RequestMetadata());

        await locked.Should().ThrowAsync<AccountLockedException>();
    }

    [Fact]
    public async Task RefreshAsync_ShouldRotateTokenAndRevokeWholeFamilyOnReuse()
    {
        var (sut, db, _, clock, tokens) = CreateSut();

        await sut.RegisterStudentAsync(new RegisterStudentRequestDto
        {
            Name = "Aluno Refresh",
            Email = "refresh@aluno.ifce.edu.br",
            Matricula = "20261001004",
            Password = "TestUser@2026!",
            ConfirmPassword = "TestUser@2026!"
        });
        await sut.ConfirmEmailAsync(tokens[0]);

        var session1 = await sut.LoginAsync(new LoginRequestDto
        {
            Email = "refresh@aluno.ifce.edu.br",
            Password = "TestUser@2026!"
        }, new RequestMetadata { IpAddress = "10.0.0.1" });

        clock.UtcNow = clock.UtcNow.AddMinutes(5);
        var session2 = await sut.RefreshAsync(session1.RawRefreshToken, new RequestMetadata { IpAddress = "10.0.0.1" });

        session2.RawRefreshToken.Should().NotBe(session1.RawRefreshToken);
        session2.Token.Should().NotBeNullOrWhiteSpace();

        // Reuse of the already-rotated token triggers family revocation
        Func<Task> reuse = () => sut.RefreshAsync(session1.RawRefreshToken, new RequestMetadata { IpAddress = "10.0.0.2" });
        await reuse.Should().ThrowAsync<UnauthorizedException>();

        var allTokens = await db.RefreshTokens.ToListAsync();
        allTokens.Should().HaveCount(2);
        allTokens.Should().OnlyContain(t => t.RevogadoEm != null);

        // New token from session2 was also revoked as part of the compromised family
        Func<Task> subsequent = () => sut.RefreshAsync(session2.RawRefreshToken, new RequestMetadata { IpAddress = "10.0.0.1" });
        await subsequent.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task ResetPasswordAsync_ShouldRevokeActiveRefreshTokensAndAcceptNewPassword()
    {
        var (sut, db, _, _, tokens) = CreateSut();

        await sut.RegisterStudentAsync(new RegisterStudentRequestDto
        {
            Name = "Aluno Reset",
            Email = "reset@aluno.ifce.edu.br",
            Matricula = "20261001005",
            Password = "OldPassword@2026!",
            ConfirmPassword = "OldPassword@2026!"
        });
        await sut.ConfirmEmailAsync(tokens[0]);

        var initialSession = await sut.LoginAsync(new LoginRequestDto
        {
            Email = "reset@aluno.ifce.edu.br",
            Password = "OldPassword@2026!"
        }, new RequestMetadata());

        await sut.ForgotPasswordAsync("reset@aluno.ifce.edu.br");
        tokens.Should().HaveCount(2);

        await sut.ResetPasswordAsync(new ResetPasswordRequestDto
        {
            Token = tokens[1],
            NewPassword = "NewPassword@2026!",
            ConfirmPassword = "NewPassword@2026!"
        });

        var storedRefresh = await db.RefreshTokens.SingleAsync();
        storedRefresh.RevogadoEm.Should().NotBeNull();

        Func<Task> refreshOld = () => sut.RefreshAsync(initialSession.RawRefreshToken, new RequestMetadata());
        await refreshOld.Should().ThrowAsync<UnauthorizedException>();

        var newSession = await sut.LoginAsync(new LoginRequestDto
        {
            Email = "reset@aluno.ifce.edu.br",
            Password = "NewPassword@2026!"
        }, new RequestMetadata());
        newSession.Token.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ResetPasswordAsync_ShouldConfirmEmailAndInvalidatePendingConfirmationToken()
    {
        var (sut, db, _, _, tokens) = CreateSut();

        await sut.RegisterStudentAsync(new RegisterStudentRequestDto
        {
            Name = "Aluno Não Confirmado",
            Email = "unconfirmed-reset@aluno.ifce.edu.br",
            Matricula = "20261001006",
            Password = "OldPassword@2026!",
            ConfirmPassword = "OldPassword@2026!"
        });
        await sut.ForgotPasswordAsync("unconfirmed-reset@aluno.ifce.edu.br");

        await sut.ResetPasswordAsync(new ResetPasswordRequestDto
        {
            Token = tokens[1],
            NewPassword = "NewPassword@2026!",
            ConfirmPassword = "NewPassword@2026!"
        });

        var user = await db.Usuarios.SingleAsync();
        user.EmailConfirmado.Should().BeTrue();

        var confirmationToken = await db.TokensEmail
            .SingleAsync(t => t.Tipo == TipoTokenEmail.ConfirmacaoEmail);
        confirmationToken.UsadoEm.Should().NotBeNull();

        var session = await sut.LoginAsync(new LoginRequestDto
        {
            Email = "unconfirmed-reset@aluno.ifce.edu.br",
            Password = "NewPassword@2026!"
        }, new RequestMetadata());
        session.Token.Should().NotBeNullOrWhiteSpace();
    }
}
