namespace Sge.Application.DTOs;

public sealed class CertificateItemDto
{
    public string Id { get; init; } = string.Empty;
    public string EventId { get; init; } = string.Empty;
    public string EventTitle { get; init; } = string.Empty;
    public string IssueDate { get; init; } = string.Empty;
    public string Workload { get; init; } = string.Empty;
    public string ValidationCode { get; init; } = string.Empty;
    public string ParticipantName { get; init; } = string.Empty;
}

public sealed class ValidatedCertificateDto
{
    public bool Valid { get; init; }
    public string ValidationCode { get; init; } = string.Empty;
    public string ParticipantName { get; init; } = string.Empty;
    public string EventTitle { get; init; } = string.Empty;
    public string Workload { get; init; } = string.Empty;
    public string IssueDate { get; init; } = string.Empty;
    public string Institution { get; init; } = "Instituto Federal do Ceará (IFCE) - Campus Cedro";
}

public sealed class IssueCertificatesRequestDto
{
    public Guid EventId { get; set; }
    public List<Guid>? AttendanceIds { get; set; }
}

public sealed class IssueResultDto
{
    public int TotalIssued { get; init; }
    public IReadOnlyList<string> IssuedCodes { get; init; } = Array.Empty<string>();
}

public sealed class AdminMetricsDto
{
    public int TotalUsers { get; init; }
    public Dictionary<string, int> UsersByRole { get; init; } = new();
    public int ActiveUsers { get; init; }
    public int InactiveUsers { get; init; }
    public int TotalEvents { get; init; }
    public int ActiveEvents { get; init; }
    public int TotalRegistrations { get; init; }
    public int ConfirmedParticipants { get; init; }
    public int PendingRegistrations { get; init; }
    public int OccupiedSlots { get; init; }
    public int IssuedCertificates { get; init; }
    public int RevokedCertificates { get; init; }
}

public sealed class AdminUserSummaryDto
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
    public string? Matricula { get; init; }
    public string? Siape { get; init; }
    public bool IsRootAdministrator { get; init; }
    public string? AvatarUrl { get; init; }
    public bool IsActive { get; init; }
    public bool EmailConfirmed { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public int RegistrationsCount { get; init; }
    public int CertificatesCount { get; init; }
}

public sealed class AdminUsersFilterQuery
{
    public string? Search { get; set; }
    public string? Role { get; set; }
    public string? Status { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
}

public sealed class UpdateUserRoleRequestDto
{
    public string Role { get; set; } = string.Empty;
}

public sealed class UpdateUserStatusRequestDto
{
    public bool IsActive { get; set; }
}

public sealed class ConfirmationEmailResultDto
{
    public string SentTo { get; init; } = string.Empty;
    public DateTimeOffset SentAt { get; init; }
}

public sealed class CancelEventRequestDto
{
    public string? Reason { get; set; }
}

public sealed class RevokeCertificateRequestDto
{
    public string? Reason { get; set; }
}

public sealed class AdminCertificateItemDto
{
    public string Id { get; init; } = string.Empty;
    public string UserId { get; init; } = string.Empty;
    public string EventId { get; init; } = string.Empty;
    public string EventTitle { get; init; } = string.Empty;
    public string IssueDate { get; init; } = string.Empty;
    public string Workload { get; init; } = string.Empty;
    public string ValidationCode { get; init; } = string.Empty;
    public string ParticipantName { get; init; } = string.Empty;
    public string ParticipantEmail { get; init; } = string.Empty;
    public string Status { get; init; } = "Valido";
}

public sealed class AuditLogEntryDto
{
    public string Id { get; init; } = string.Empty;
    public string ActorName { get; init; } = string.Empty;
    public string ActorEmail { get; init; } = string.Empty;
    public string Action { get; init; } = string.Empty;
    public string TargetType { get; init; } = string.Empty;
    public string TargetLabel { get; init; } = string.Empty;
    public DateTimeOffset CreatedAt { get; init; }
}
