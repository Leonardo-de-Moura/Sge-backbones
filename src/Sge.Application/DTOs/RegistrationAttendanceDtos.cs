namespace Sge.Application.DTOs;

public sealed class CreateRegistrationRequestDto
{
    public Guid EventId { get; set; }
}

public sealed class RegistrationDto
{
    public string Id { get; init; } = string.Empty;
    public string EventId { get; init; } = string.Empty;
    public string EventTitle { get; init; } = string.Empty;
    public string Date { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string TicketCode { get; init; } = string.Empty;
    public string? MeetingUrl { get; init; }
}

public sealed class StudentParticipationDto
{
    public string EventId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public DateTimeOffset StartDate { get; init; }
    public DateTimeOffset EndDate { get; init; }
    public string Location { get; init; } = string.Empty;
    public string Modality { get; init; } = string.Empty;
    public string OrganizerName { get; init; } = string.Empty;
    public string AttendanceStatus { get; init; } = string.Empty;
    public string CertificateStatus { get; init; } = string.Empty;
    public string? CertificateId { get; init; }
}

public sealed class TicketDetailsDto
{
    public string Id { get; init; } = string.Empty;
    public string Organizer { get; init; } = string.Empty;
    public string Year { get; init; } = string.Empty;
    public string EventTitle { get; init; } = string.Empty;
    public string? EventDescription { get; init; }
    public string Date { get; init; } = string.Empty;
    public string Time { get; init; } = string.Empty;
    public string Location { get; init; } = string.Empty;
    public string StatusLabel { get; init; } = string.Empty;
    public string TicketNumber { get; init; } = string.Empty;
    public string ParticipantName { get; init; } = string.Empty;
    public string ParticipantMatricula { get; init; } = string.Empty;
}

public sealed class ParticipantAttendanceDto
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Matricula { get; init; } = string.Empty;
    public string Status { get; init; } = "pendente";
    public string RegistrationStatus { get; init; } = "confirmado";
    public DateTimeOffset? CheckInAt { get; init; }
    public string? AvatarUrl { get; init; }
    public bool CertificateIssued { get; init; }
}

public sealed class UpdateAttendanceRequestDto
{
    public string Status { get; set; } = string.Empty;
}

public sealed class BulkAttendanceItemDto
{
    public Guid Id { get; set; }
    public string Status { get; set; } = string.Empty;
}

public sealed class BulkAttendanceRequestDto
{
    public Guid EventId { get; set; }
    public List<BulkAttendanceItemDto> Attendances { get; set; } = new();
}

public sealed class QrCheckInRequestDto
{
    public string Token { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}

public sealed class CheckInResultDto
{
    public string EventId { get; init; } = string.Empty;
    public string EventTitle { get; init; } = string.Empty;
    public string Status { get; init; } = "aguardando_aprovacao";
    public DateTimeOffset CheckedInAt { get; init; }
    public bool AlreadyRegistered { get; init; }
}

public sealed class GenerateQrCodeRequestDto
{
    public bool ForceGenerate { get; set; }
}

public sealed class EventQrCodeDto
{
    public string EventId { get; init; } = string.Empty;
    public string EventTitle { get; init; } = string.Empty;
    public string Token { get; init; } = string.Empty;
    public DateTimeOffset GeneratedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public bool IsActive { get; init; }
}
