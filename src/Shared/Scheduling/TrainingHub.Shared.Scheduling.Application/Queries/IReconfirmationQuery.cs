namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Checks an invitation against the current appointment, holder and reply at delivery.</summary>
public interface IReconfirmationQuery
{
    /// <summary>Returns no addressee when the invitation no longer applies.</summary>
    Task<ReconfirmationDto?> FindAsync(Guid enrollmentId, Guid firstScheduleId, DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>The participant and first class to name in an invitation.</summary>
public sealed record ReconfirmationDto(Guid ParticipantId, string? Title, DateTimeOffset StartsAt);
