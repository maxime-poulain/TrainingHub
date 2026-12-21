using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>One member can attend or teach only one class at a time.</summary>
public static class MemberCommitments
{
    /// <summary>Report the first conflicting appointment without naming its session or anyone in it.</summary>
    public static Result Check(IEnumerable<OccurrenceSchedule> requested, IEnumerable<OccurrenceSchedule> commitments)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(commitments);

        var appointments = commitments.OrderBy(slot => slot.StartsAt).ThenBy(slot => slot.EndsAt).ToArray();
        foreach (var slot in requested.OrderBy(slot => slot.StartsAt))
        {
            var conflict = appointments.FirstOrDefault(slot.Overlaps);
            if (conflict is not null)
            {
                return Result.Failure(TrainingSessionErrorCodes.CommitmentConflict,
                    FormattableString.Invariant($"{conflict.StartsAt:yyyy-MM-ddTHH:mmZ}/{conflict.EndsAt:yyyy-MM-ddTHH:mmZ}"));
            }
        }

        return Result.Success();
    }
}
