namespace Sge.Application.DTOs;

public sealed class EventUpdateChangeDto
{
    public string Field { get; init; } = string.Empty;
    public string PreviousValue { get; init; } = string.Empty;
    public string CurrentValue { get; init; } = string.Empty;
}

public sealed class EventUpdateEmailDto
{
    public string EventTitle { get; init; } = string.Empty;
    public string OrganizerName { get; init; } = string.Empty;
    public IReadOnlyList<EventUpdateChangeDto> Changes { get; init; } = Array.Empty<EventUpdateChangeDto>();
}

public sealed class ActivityDto
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string? Type { get; init; }
    public string Time { get; init; } = string.Empty;
    public DateTimeOffset? StartDate { get; init; }
    public DateTimeOffset? EndDate { get; init; }
    public string? Speaker { get; init; }
    public string? Location { get; init; }
    public int? AvailableSlots { get; init; }
    public int Order { get; init; } = 1;
}

public sealed class CreateActivityDto
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Type { get; set; }
    public string Time { get; set; } = string.Empty;
    public DateTimeOffset? StartDate { get; set; }
    public DateTimeOffset? EndDate { get; set; }
    public string? Speaker { get; set; }
    public string? Location { get; set; }
    public int? AvailableSlots { get; set; }
    public int Order { get; set; } = 1;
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
    public string? MeetingUrl { get; init; }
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
    public string? MeetingUrl { get; set; }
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
    public string? MeetingUrl { get; set; }
    public List<CreateActivityDto>? Activities { get; set; }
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
    public int OccupiedSlots { get; init; }
    public int ConfirmedParticipants { get; init; }
    public int PendingRegistrations { get; init; }
    public int TodayNewEnrolledCount { get; init; }
    public int ConfirmedAttendancePercentage { get; init; }
    public int IssuedCertificatesCount { get; init; }
    public int PendingCertificatesCount { get; init; }
}

public sealed class PerformanceDashboardFilterQuery
{
    public DateTimeOffset? StartDateFrom { get; set; }
    public DateTimeOffset? StartDateTo { get; set; }
    public string? Category { get; set; }
    public string? Status { get; set; }
    public Guid? EventId { get; set; }
    public Guid? OrganizerId { get; set; }
}

public sealed class PerformanceDashboardDto
{
    public int TotalEvents { get; init; }
    public int UpcomingEvents { get; init; }
    public int CompletedEvents { get; init; }
    public int TotalRegistrations { get; init; }
    public int ConfirmedParticipants { get; init; }
    public int PendingRegistrations { get; init; }
    public int AttendanceCount { get; init; }
    public decimal AttendanceRate { get; init; }
    public decimal OccupancyRate { get; init; }
    public IReadOnlyList<EventPerformanceDto> Events { get; init; } = Array.Empty<EventPerformanceDto>();
    public IReadOnlyList<RegistrationTrendDto> RegistrationTrend { get; init; } = Array.Empty<RegistrationTrendDto>();
    public IReadOnlyList<PerformanceDimensionDto> Categories { get; init; } = Array.Empty<PerformanceDimensionDto>();
    public IReadOnlyList<PerformanceDimensionDto> Locations { get; init; } = Array.Empty<PerformanceDimensionDto>();
    public IReadOnlyList<ProfessorFilterOptionDto> Professors { get; init; } = Array.Empty<ProfessorFilterOptionDto>();
}

public sealed class EventPerformanceDto
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string OrganizerName { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTimeOffset StartDate { get; init; }
    public string Location { get; init; } = string.Empty;
    public int TotalSlots { get; init; }
    public int Registrations { get; init; }
    public int ConfirmedParticipants { get; init; }
    public int PendingRegistrations { get; init; }
    public int AttendanceCount { get; init; }
    public decimal AttendanceRate { get; init; }
    public decimal OccupancyRate { get; init; }
}

public sealed class RegistrationTrendDto
{
    public string Period { get; init; } = string.Empty;
    public int Registrations { get; init; }
    public int ConfirmedParticipants { get; init; }
    public int PendingRegistrations { get; init; }
    public int AttendanceCount { get; init; }
}

public sealed class EventCapacityDiscrepancyDto
{
    public string EventId { get; init; } = string.Empty;
    public string EventTitle { get; init; } = string.Empty;
    public string EventStatus { get; init; } = string.Empty;
    public int TotalSlots { get; init; }
    public int StoredOccupiedSlots { get; init; }
    public int CalculatedOccupiedSlots { get; init; }
    public int Difference { get; init; }
}

public sealed class PerformanceDimensionDto
{
    public string Name { get; init; } = string.Empty;
    public int Count { get; init; }
}

public sealed class ProfessorFilterOptionDto
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
}
