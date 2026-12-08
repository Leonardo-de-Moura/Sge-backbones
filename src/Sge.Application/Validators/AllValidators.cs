using System.Text.RegularExpressions;
using FluentValidation;
using Sge.Application.DTOs;
using Sge.Domain.Common;

namespace Sge.Application.Validators;

internal static class ValidationRules
{
    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> rule)
        => rule
            .NotEmpty().WithMessage("A senha é obrigatória.")
            .MinimumLength(8).WithMessage("A senha deve ter pelo menos 8 caracteres.")
            .MaximumLength(128).WithMessage("A senha deve ter no máximo 128 caracteres.")
            .Matches("[A-Za-z]").WithMessage("A senha deve conter letras.")
            .Matches(@"\d").WithMessage("A senha deve conter números.");

    public static int ExtractWorkloadHours(string? workload)
    {
        if (string.IsNullOrWhiteSpace(workload)) return 0;
        var match = Regex.Match(workload, @"\d+");
        return match.Success && int.TryParse(match.Value, out var hours) ? hours : 0;
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequestDto>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().WithMessage("Informe seu e-mail.").EmailAddress().WithMessage("Informe um e-mail válido.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Informe sua senha.");
    }
}

public sealed class RegisterStudentValidator : AbstractValidator<RegisterStudentRequestDto>
{
    public RegisterStudentValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MinimumLength(3).MaximumLength(150).WithMessage("Informe seu nome completo (mínimo 3 caracteres).");
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254).WithMessage("Informe um e-mail válido.");
        RuleFor(x => x.Matricula).Must(value => string.IsNullOrWhiteSpace(value) || value.Trim().Length is >= 4 and <= 40)
            .WithMessage("A matrícula, quando informada, deve ter entre 4 e 40 caracteres.");
        RuleFor(x => x.Password).StrongPassword();
        RuleFor(x => x.ConfirmPassword).Equal(x => x.Password).WithMessage("As senhas não coincidem.");
    }
}

public sealed class RegisterTeacherValidator : AbstractValidator<RegisterTeacherRequestDto>
{
    public RegisterTeacherValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MinimumLength(3).MaximumLength(150).WithMessage("Informe seu nome completo (mínimo 3 caracteres).");
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254).WithMessage("Informe um e-mail institucional válido.");
        RuleFor(x => x.Siape).NotEmpty().MinimumLength(4).MaximumLength(40).WithMessage("Informe um número SIAPE válido.");
        RuleFor(x => x.Password).StrongPassword();
        RuleFor(x => x.ConfirmPassword).Equal(x => x.Password).WithMessage("As senhas não coincidem.");
    }
}

public sealed class ConfirmEmailValidator : AbstractValidator<ConfirmEmailRequestDto>
{
    public ConfirmEmailValidator()
    {
        RuleFor(x => x.Token).NotEmpty().WithMessage("Token de confirmação é obrigatório.");
    }
}

public sealed class ConfirmationEmailRequestValidator : AbstractValidator<ConfirmationEmailRequestDto>
{
    public ConfirmationEmailRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().WithMessage("Informe um e-mail válido.");
    }
}

public sealed class ForgotPasswordValidator : AbstractValidator<ForgotPasswordRequestDto>
{
    public ForgotPasswordValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().WithMessage("Informe um e-mail válido.");
    }
}

public sealed class ResetPasswordValidator : AbstractValidator<ResetPasswordRequestDto>
{
    public ResetPasswordValidator()
    {
        RuleFor(x => x.Token).NotEmpty().WithMessage("Token de redefinição ausente.");
        RuleFor(x => x.NewPassword).StrongPassword();
        RuleFor(x => x.ConfirmPassword).Equal(x => x.NewPassword).WithMessage("As senhas digitadas não coincidem.");
    }
}

public sealed class UpdateProfileValidator : AbstractValidator<UpdateProfileRequestDto>
{
    public UpdateProfileValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MinimumLength(3).MaximumLength(150).WithMessage("Nome deve ter entre 3 e 150 caracteres.");
        RuleFor(x => x.Matricula).MaximumLength(40);
        RuleFor(x => x.Siape).MaximumLength(40);
        RuleFor(x => x.AvatarUrl)
            .MaximumLength(500)
            .Must(url => string.IsNullOrWhiteSpace(url) || Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps))
            .WithMessage("AvatarUrl deve ser uma URL HTTP/HTTPS válida.");
    }
}

public sealed class ChangePasswordValidator : AbstractValidator<ChangePasswordRequestDto>
{
    public ChangePasswordValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().WithMessage("Informe a senha atual.");
        RuleFor(x => x.NewPassword).StrongPassword();
        RuleFor(x => x.ConfirmPassword).Equal(x => x.NewPassword).WithMessage("As senhas não coincidem.");
    }
}

public sealed class CreateEventValidator : AbstractValidator<CreateEventRequestDto>
{
    public CreateEventValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MinimumLength(3).MaximumLength(200).WithMessage("Informe o título do evento.");
        RuleFor(x => x.Description).NotEmpty().MinimumLength(10).WithMessage("Descreva o evento com pelo menos 10 caracteres.");
        RuleFor(x => x.Category).NotEmpty().MaximumLength(60).WithMessage("Selecione uma categoria.");
        RuleFor(x => x.Modality).Must(m => DomainMappings.TryParseModalidade(m, out _)).WithMessage("Modalidade inválida (Presencial, Online ou Híbrido).");
        RuleFor(x => x.Workload)
            .NotEmpty().MaximumLength(40)
            .Must(w => ValidationRules.ExtractWorkloadHours(w) > 0)
            .WithMessage("Informe uma carga horária válida com horas positivas (ex.: 4 horas).");
        RuleFor(x => x.Location).NotEmpty().MinimumLength(3).MaximumLength(200).WithMessage("Informe o local do evento.");
        RuleFor(x => x.TotalSlots).GreaterThan(0).LessThanOrEqualTo(50000).WithMessage("Informe ao menos 1 vaga.");
        RuleFor(x => x).Must(x => (x.EndDate ?? x.StartDate) >= x.StartDate.AddMinutes(15))
            .WithMessage("O horário de término deve ser posterior ao início e o evento deve durar pelo menos 15 minutos.");
    }
}

public sealed class UpdateEventValidator : AbstractValidator<UpdateEventRequestDto>
{
    public UpdateEventValidator()
    {
        When(x => x.Title is not null, () => RuleFor(x => x.Title!).MinimumLength(3).MaximumLength(200));
        When(x => x.Description is not null, () => RuleFor(x => x.Description!).MinimumLength(10));
        When(x => x.Category is not null, () => RuleFor(x => x.Category!).NotEmpty().MaximumLength(60));
        When(x => x.Modality is not null, () => RuleFor(x => x.Modality!).Must(m => DomainMappings.TryParseModalidade(m, out _)).WithMessage("Modalidade inválida."));
        When(x => x.Status is not null, () => RuleFor(x => x.Status!).Must(s => DomainMappings.TryParseStatusEvento(s, out _)).WithMessage("Status de evento inválido."));
        When(x => x.Workload is not null, () => RuleFor(x => x.Workload!).MaximumLength(40).Must(w => ValidationRules.ExtractWorkloadHours(w) > 0).WithMessage("Carga horária inválida."));
        When(x => x.TotalSlots.HasValue, () => RuleFor(x => x.TotalSlots!.Value).GreaterThan(0).LessThanOrEqualTo(50000));
    }
}

public sealed class CreateRegistrationValidator : AbstractValidator<CreateRegistrationRequestDto>
{
    public CreateRegistrationValidator()
    {
        RuleFor(x => x.EventId).NotEmpty().WithMessage("Evento obrigatório.");
    }
}

public sealed class UpdateAttendanceValidator : AbstractValidator<UpdateAttendanceRequestDto>
{
    public UpdateAttendanceValidator()
    {
        RuleFor(x => x.Status).Must(s => DomainMappings.TryParseStatusPresenca(s, out _)).WithMessage("Status de presença inválido.");
    }
}

public sealed class BulkAttendanceValidator : AbstractValidator<BulkAttendanceRequestDto>
{
    public BulkAttendanceValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Attendances).NotNull();
        RuleForEach(x => x.Attendances).ChildRules(item =>
        {
            item.RuleFor(i => i.Id).NotEmpty();
            item.RuleFor(i => i.Status).Must(s => DomainMappings.TryParseStatusPresenca(s, out _)).WithMessage("Status de presença inválido.");
        });
    }
}

public sealed class QrCheckInValidator : AbstractValidator<QrCheckInRequestDto>
{
    public QrCheckInValidator()
    {
        RuleFor(x => x.Token).NotEmpty().WithMessage("Token do QR Code é obrigatório.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Nome completo é obrigatório.");
        RuleFor(x => x.Email).NotEmpty().EmailAddress().WithMessage("Informe um e-mail válido.");
    }
}

public sealed class IssueCertificatesValidator : AbstractValidator<IssueCertificatesRequestDto>
{
    public IssueCertificatesValidator()
    {
        RuleFor(x => x.EventId).NotEmpty().WithMessage("Evento é obrigatório.");
    }
}

public sealed class UpdateUserRoleValidator : AbstractValidator<UpdateUserRoleRequestDto>
{
    public UpdateUserRoleValidator()
    {
        RuleFor(x => x.Role).Must(r => DomainMappings.TryParsePapel(r, out _)).WithMessage("Papel inválido.");
    }
}
