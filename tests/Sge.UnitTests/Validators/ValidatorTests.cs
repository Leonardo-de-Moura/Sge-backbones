using FluentAssertions;
using Sge.Application.DTOs;
using Sge.Application.Validators;
using Xunit;

namespace Sge.UnitTests.Validators;

public sealed class ValidatorTests
{
    [Fact]
    public void RegisterStudentValidator_ShouldRejectWeakPasswordAndAcceptStrongPassword()
    {
        var validator = new RegisterStudentValidator();

        var weakResult = validator.Validate(new RegisterStudentRequestDto
        {
            Name = "Carlos Alberto",
            Email = "carlos@aluno.ifce.edu.br",
            Matricula = "20260001",
            Password = "123",
            ConfirmPassword = "123"
        });
        weakResult.IsValid.Should().BeFalse();

        var strongResult = validator.Validate(new RegisterStudentRequestDto
        {
            Name = "Carlos Alberto",
            Email = "carlos@aluno.ifce.edu.br",
            Matricula = "20260001",
            Password = "StrongPassword@2026",
            ConfirmPassword = "StrongPassword@2026"
        });
        strongResult.IsValid.Should().BeTrue();
    }

    [Fact]
    public void CreateEventValidator_ShouldRejectInvertedDatesAndInvalidWorkload()
    {
        var validator = new CreateEventValidator();
        var start = new DateTimeOffset(2026, 8, 10, 14, 0, 0, TimeSpan.Zero);

        var result = validator.Validate(new CreateEventRequestDto
        {
            Title = "Evento Teste",
            Description = "Descrição completa com mais de dez caracteres.",
            Category = "Palestra",
            Modality = "Presencial",
            StartDate = start,
            EndDate = start.AddHours(-2),
            Workload = "sem horas",
            Location = "Auditório",
            TotalSlots = 50
        });

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.ErrorMessage.Contains("término"));
        result.Errors.Should().Contain(e => e.ErrorMessage.Contains("carga horária"));
    }

    [Fact]
    public void UpdateProfileValidator_ShouldRejectNonHttpAvatarUrls()
    {
        var validator = new UpdateProfileValidator();

        var invalid = validator.Validate(new UpdateProfileRequestDto
        {
            Name = "Maria Clara",
            AvatarUrl = "javascript:alert(1)"
        });
        invalid.IsValid.Should().BeFalse();

        var valid = validator.Validate(new UpdateProfileRequestDto
        {
            Name = "Maria Clara",
            AvatarUrl = "https://cdn.ifce.edu.br/avatars/maria.png"
        });
        valid.IsValid.Should().BeTrue();
    }
}
