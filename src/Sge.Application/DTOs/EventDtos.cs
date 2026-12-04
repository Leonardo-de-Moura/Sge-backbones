namespace Sge.Application.DTOs;

public sealed class ActivityDto
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Time { get; init; } = string.Empty;
    public string? Speaker { get; init; }
    public string? Location { get; init; }
}

public sealed class CreateActivityDto
{
    public string Title { get; set; } = string.Empty;
    public string Time { get; set; } = string.Empty;
    public string? Speaker { get; set; }
    public string? Location { get; set; }
}

public sealed class EventDto
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string Modality { get; init; } = string.Empty;
    public DateTimeOffset StartDate { get; init; }
    public DateTimeOffset EndDate { get; init; }
    public string DayMonth { get; init; } = string.Empty;
    public string Workload { get; init; } = string.Empty;
    public string Location { get; init; } = string.Empty;
    public int TotalSlots { get; init; }
    public int EnrolledSlots { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? ImageUrl { get; init; }
    public string OrganizerId { get; init; } = string.Empty;
    public string OrganizerName { get; init; } = string.Empty;
    public string OrganizerEmail { get; init; } = string.Empty;
    public IReadOnlyList<ActivityDto> Activities { get; init; } = Array.Empty<ActivityDto>();
}

public sealed class CreateEventRequestDto
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Modality { get; set; } = "Presencial";
    public DateTimeOffset StartDate { get; set; }
    public DateTimeOffset? EndDate { get; set; }
    public string Workload { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public int TotalSlots { get; set; }
    public string? DayMonth { get; set; }
    public string? ImageUrl { get; set; }
    public List<CreateActivityDto>? Activities { get; set; }
}

public sealed class UpdateEventRequestDto
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? Category { get; set; }
    public string? Modality { get; set; }
    public DateTimeOffset? StartDate { get; set; }
    public DateTimeOffset? EndDate { get; set; }
    public string? Workload { get; set; }
    public string? Location { get; set; }
    public int? TotalSlots { get; set; }
    public string? DayMonth { get; set; }
    public string? Status { get; set; }
    public string? ImageUrl { get; set; }
}

public sealed class EventFilterQuery
{
    public string? Search { get; set; }
    public string? Category { get; set; }
    public string? Modality { get; set; }
    public string? Status { get; set; }
    public int? Page { get; set; }
    public int? PageSize { get; set; }
}

public sealed class DashboardStatsDto
{
    public int EventsUnderManagement { get; init; }
    public int ActiveEventsCount { get; init; }
    public int TotalEnrolledCount { get; init; }
    public int TodayNewEnrolledCount { get; init; }
    public int ConfirmedAttendancePercentage { get; init; }
    public int IssuedCertificatesCount { get; init; }
    public int PendingCertificatesCount { get; init; }
}
