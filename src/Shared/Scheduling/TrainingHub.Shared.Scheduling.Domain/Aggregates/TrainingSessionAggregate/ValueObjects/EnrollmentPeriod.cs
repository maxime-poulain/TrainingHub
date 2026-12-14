using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// The stretch of time during which a session can be enrolled in.
/// </summary>
/// <remarks>
/// It opens at an instant and closes at another: the opening instant is inside the period, the
/// closing one is not. That it must close before the first occurrence starts is the session's rule
/// rather than this value's, because only the session knows its occurrences.
/// </remarks>
public sealed class EnrollmentPeriod : ValueObject
{
    /// <summary>
    /// The instant enrollment opens, in UTC.
    /// </summary>
    public DateTimeOffset OpensAt { get; private init; }

    /// <summary>
    /// The instant enrollment closes, in UTC.
    /// </summary>
    public DateTimeOffset ClosesAt { get; private init; }

    private EnrollmentPeriod(DateTimeOffset opensAt, DateTimeOffset closesAt)
    {
        OpensAt = opensAt;
        ClosesAt = closesAt;
    }

    /// <summary>
    /// Builds an <see cref="EnrollmentPeriod"/> from two instants.
    /// </summary>
    /// <param name="opensAt">The instant enrollment opens.</param>
    /// <param name="closesAt">The instant enrollment closes.</param>
    /// <returns>The value, or the rule it broke.</returns>
    public static Result<EnrollmentPeriod> Create(DateTimeOffset opensAt, DateTimeOffset closesAt)
    {
        if (closesAt <= opensAt)
        {
            return Result<EnrollmentPeriod>.Failure(TrainingSessionErrorCodes.EnrollmentClosesBeforeItOpens,
                "Enrollment closes after it opens.");
        }

        return Result<EnrollmentPeriod>.Success(
            new EnrollmentPeriod(opensAt.ToUniversalTime(), closesAt.ToUniversalTime()));
    }

    /// <summary>
    /// Builds an <see cref="EnrollmentPeriod"/> from two days and two times of day, read as the
    /// time in Brussels.
    /// </summary>
    /// <remarks>
    /// Written the way a trainer says it — enrollment opens on the first of March at nine and
    /// closes on the twentieth at six — and kept as two instants, like an occurrence's schedule.
    /// </remarks>
    /// <param name="opensOn">The day enrollment opens, in Brussels.</param>
    /// <param name="opensAt">The time of day it opens, in Brussels.</param>
    /// <param name="closesOn">The day enrollment closes, in Brussels.</param>
    /// <param name="closesAt">The time of day it closes, in Brussels.</param>
    /// <returns>The value, or every rule it broke.</returns>
    public static Result<EnrollmentPeriod> CreateInBrusselsTime(
        DateOnly opensOn,
        TimeOnly opensAt,
        DateOnly closesOn,
        TimeOnly closesAt)
    {
        var errors = new ErrorCollection();

        var opening = BrusselsTime.Resolve(opensOn, opensAt, errors);
        var closing = BrusselsTime.Resolve(closesOn, closesAt, errors);

        return errors.Match(() => Create(opening, closing), Result<EnrollmentPeriod>.Failure);
    }

    /// <summary>
    /// Whether enrollment has opened at a given instant.
    /// </summary>
    /// <param name="instant">The instant asked about.</param>
    /// <returns><see langword="true"/> from the opening instant onward.</returns>
    public bool HasOpenedAt(DateTimeOffset instant) => instant >= OpensAt;

    /// <summary>
    /// Whether enrollment has closed at a given instant.
    /// </summary>
    /// <param name="instant">The instant asked about.</param>
    /// <returns><see langword="true"/> from the closing instant onward.</returns>
    public bool HasClosedAt(DateTimeOffset instant) => instant >= ClosesAt;

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return OpensAt;
        yield return ClosesAt;
    }
}
