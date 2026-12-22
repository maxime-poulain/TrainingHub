namespace TrainingHub.Shared.Scheduling.Api.Contracts.Accommodations;

/// <summary>What one participant asked to have arranged, for the classes the caller must act on.</summary>
public sealed class AccommodationRequestHttpResponse
{
    /// <summary>The participant's enrollment.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The participant's first name, if known.</summary>
    public string? Firstname { get; init; }

    /// <summary>The participant's last name, if known.</summary>
    public string? Lastname { get; init; }

    /// <summary>What to arrange, by name.</summary>
    public required List<string> Needs { get; init; }

    /// <summary>When the participant agreed to share it.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>The classes it is for, earliest first, among those the caller answers for.</summary>
    public required List<AccommodatedOccurrenceHttpResponse> Classes { get; init; }
}
