using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;

/// <summary>
/// The class of another session a make-up points at, with the start it was read with.
/// </summary>
/// <remarks>
/// Whether the class may host the participant is decided with its session, never here.
/// </remarks>
public sealed class HostClass : ValueObject
{
    /// <summary>The session that gives the class.</summary>
    public TrainingSessionId TrainingSessionId { get; private init; }

    /// <summary>The class.</summary>
    public TrainingOccurrenceId TrainingOccurrenceId { get; private init; }

    /// <summary>When the class started, as it stood when it was named.</summary>
    public DateTimeOffset StartsAt { get; private init; }

    private HostClass(TrainingSessionId trainingSessionId, TrainingOccurrenceId trainingOccurrenceId, DateTimeOffset startsAt)
    {
        TrainingSessionId = trainingSessionId;
        TrainingOccurrenceId = trainingOccurrenceId;
        StartsAt = startsAt;
    }

    /// <summary>Names a class of a session as it stands now.</summary>
    /// <param name="trainingSessionId">The session that gives the class.</param>
    /// <param name="trainingOccurrenceId">The class.</param>
    /// <param name="startsAt">Its start.</param>
    /// <returns>The class named, or a refusal when no start was given.</returns>
    public static Result<HostClass> Create(
        TrainingSessionId trainingSessionId, TrainingOccurrenceId trainingOccurrenceId, DateTimeOffset startsAt)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionId);
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);

        return startsAt == default
            ? Result<HostClass>.Failure(MakeUpErrorCodes.InvalidHost, "Choose a class that has a date.")
            : Result<HostClass>.Success(new HostClass(trainingSessionId, trainingOccurrenceId, startsAt));
    }

    internal HostClass MovedTo(DateTimeOffset startsAt) => new(TrainingSessionId, TrainingOccurrenceId, startsAt);

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return TrainingSessionId;
        yield return TrainingOccurrenceId;
        yield return StartsAt;
    }
}
