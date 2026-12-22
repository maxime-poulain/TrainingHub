using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// The practical needs a participant shares in order to attend a session, and their consent.
/// </summary>
/// <remarks>
/// A practical need can reveal something about somebody's health. The request therefore lives on
/// the enrollment it helps, is never copied out of it, and is deleted with it: no event, no
/// integration fact and no history holds one (ADR 0202).
/// </remarks>
public sealed class AccommodationRequest : ValueObject
{
    private readonly AccommodationNeed[] _needs;

    /// <summary>What to arrange, each need once, in the order they are offered.</summary>
    public IReadOnlyList<AccommodationNeed> Needs => _needs.AsReadOnly();

    /// <summary>The agreement to share those needs, and no others.</summary>
    public AccommodationConsent Consent { get; private init; }

    private AccommodationRequest(AccommodationNeed[] needs, AccommodationConsent consent)
    {
        _needs = needs;
        Consent = consent;
    }

    /// <summary>
    /// Builds a request from the needs chosen and the consent that covers them.
    /// </summary>
    /// <param name="needs">The needs, in any order; one named twice counts once.</param>
    /// <param name="consent">The consent given for them.</param>
    /// <returns>The request, or a refusal when no need was chosen.</returns>
    public static Result<AccommodationRequest> Create(IReadOnlyCollection<AccommodationNeed> needs, AccommodationConsent consent)
    {
        ArgumentNullException.ThrowIfNull(needs);
        ArgumentNullException.ThrowIfNull(consent);

        return needs.Count == 0
            ? Result<AccommodationRequest>.Failure(EnrollmentErrorCodes.NoAccommodationNeed,
                "Choose at least one need, or withdraw your request.")
            : Result<AccommodationRequest>.Success(
                new AccommodationRequest([.. AccommodationNeed.All.Where(needs.Contains)], consent));
    }

    /// <summary>
    /// Whether a class still leaves something to arrange: it is not over, or waits for a trainer or
    /// a new date. Once it is over, its organizers have no reason left to read a need for it.
    /// </summary>
    /// <param name="occurrence">The class.</param>
    /// <param name="now">The present instant.</param>
    /// <returns><see langword="true"/> while the class is still ahead or under way.</returns>
    public static bool MayConcern(TrainingOccurrence occurrence, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(occurrence);

        return occurrence.NeedsReplacement || occurrence.Schedule.EndsAt > now;
    }

    /// <summary>
    /// Whether a class moved to another place after this request was made, so that what was arranged
    /// has to be checked there again (SES-29).
    /// </summary>
    /// <param name="occurrence">The class.</param>
    /// <returns><see langword="true"/> when its place changed since the participant agreed.</returns>
    public bool PrecedesAMoveOf(TrainingOccurrence occurrence)
    {
        ArgumentNullException.ThrowIfNull(occurrence);

        return occurrence.VenueChanges.Any(change => change.ChangedAt >= Consent.GivenAt);
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        foreach (var need in _needs)
        {
            yield return need;
        }

        yield return Consent;
    }
}
