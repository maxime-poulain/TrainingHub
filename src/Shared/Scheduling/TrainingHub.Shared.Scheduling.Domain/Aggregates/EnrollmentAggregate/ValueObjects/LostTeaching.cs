using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// The teaching one participant was promised and never owes, whatever the session delivers: the
/// occurrences called off since they enrolled (ADR 0194), and those they declined once moved (ADR 0196).
/// </summary>
/// <remarks>
/// It belongs to one enrollment. Two participants of the same session can have lost different
/// occurrences, because one enrolled after an occurrence was already gone or declined another.
/// </remarks>
public sealed class LostTeaching : ValueObject
{
    /// <summary>Nothing was lost: what is owed follows from the session's occurrences alone.</summary>
    public static readonly LostTeaching None = new(TimeSpan.Zero, []);

    private readonly HashSet<TrainingOccurrenceId> _declined;

    /// <summary>How long the canceled occurrences were to last, added to what the price covers.</summary>
    public TimeSpan Canceled { get; private init; }

    private LostTeaching(TimeSpan canceled, HashSet<TrainingOccurrenceId> declined)
    {
        Canceled = canceled;
        _declined = declined;
    }

    /// <summary>
    /// Whether the participant declined an occurrence their session keeps: it counts in what the
    /// price covers and never as taught to them, whoever else attended it.
    /// </summary>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <returns>Whether they declined it.</returns>
    public bool Declined(TrainingOccurrenceId trainingOccurrenceId) => _declined.Contains(trainingOccurrenceId);

    /// <summary>
    /// Establishes what a participant lost.
    /// </summary>
    /// <param name="enrolledAt">When they enrolled.</param>
    /// <param name="canceledOccurrences">The occurrences their session called off, whenever that was.</param>
    /// <param name="declined">The occurrences they declined.</param>
    /// <returns>What they lost.</returns>
    public static LostTeaching Since(
        DateTimeOffset enrolledAt,
        IEnumerable<CanceledOccurrence> canceledOccurrences,
        IEnumerable<DeclinedOccurrence> declined)
    {
        ArgumentNullException.ThrowIfNull(canceledOccurrences);
        ArgumentNullException.ThrowIfNull(declined);

        return new LostTeaching(canceledOccurrences
            .Where(occurrence => occurrence.WasPromisedTo(enrolledAt))
            .Aggregate(TimeSpan.Zero, (total, occurrence) => total + occurrence.Schedule.Duration),
            [.. declined.Select(occurrence => occurrence.TrainingOccurrenceId)]);
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Canceled;
        foreach (var occurrence in _declined.OrderBy(id => id.Value))
        {
            yield return occurrence;
        }
    }
}
