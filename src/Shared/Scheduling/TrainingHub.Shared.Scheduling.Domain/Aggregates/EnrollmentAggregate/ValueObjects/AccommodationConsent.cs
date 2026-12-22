using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// The participant's explicit agreement to share their practical needs with whoever must act on them.
/// </summary>
/// <remarks>
/// It exists only once given, so a request without it cannot be built. It keeps when it was given,
/// as evidence, and goes with the request it covers (ADR 0202).
/// </remarks>
public sealed class AccommodationConsent : ValueObject
{
    /// <summary>When the participant agreed.</summary>
    public DateTimeOffset GivenAt { get; private init; }

    private AccommodationConsent(DateTimeOffset givenAt) => GivenAt = givenAt;

    /// <summary>
    /// Records the participant's answer to the consent question.
    /// </summary>
    /// <param name="given">Whether they agreed.</param>
    /// <param name="givenAt">When they answered.</param>
    /// <returns>The consent, or a refusal when it was not given.</returns>
    public static Result<AccommodationConsent> Create(bool given, DateTimeOffset givenAt)
        => given
            ? Result<AccommodationConsent>.Success(new AccommodationConsent(givenAt.ToUniversalTime()))
            : Result<AccommodationConsent>.Failure(EnrollmentErrorCodes.AccommodationConsentRequired,
                "Your needs can be shared only if you agree to it.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return GivenAt;
    }
}
