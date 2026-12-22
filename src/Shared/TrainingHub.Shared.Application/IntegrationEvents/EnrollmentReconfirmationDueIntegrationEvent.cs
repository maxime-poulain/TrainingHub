namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>A holder was due an invitation to reconfirm this revision of the first class.</summary>
public sealed record EnrollmentReconfirmationDueIntegrationEvent(Guid EnrollmentId, Guid FirstScheduleId) : IntegrationEvent;
