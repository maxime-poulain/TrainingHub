namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainerCalendars;

/// <summary>One private declaration.</summary>
public sealed class UnavailabilityHttpResponse
{
    /// <summary>The declaration to change or remove.</summary>
    public required Guid Id { get; init; }

    /// <summary>The first instant.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>The exclusive end.</summary>
    public required DateTimeOffset EndsAt { get; init; }
}
