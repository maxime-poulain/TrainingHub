using System.Linq.Expressions;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// The one description of how a training session becomes its read model, used by both stacks.
/// </summary>
/// <remarks>
/// Written as an expression so the CQRS query can hand it to the database and read columns, and
/// compiled once so the layered service can apply the very same mapping to an aggregate it
/// loaded. One description, so the two stacks cannot answer two shapes.
/// </remarks>
public static class TrainingSessionProjections
{
    /// <summary>
    /// How a session becomes its read model, its occurrences in the order they take place.
    /// </summary>
    public static readonly Expression<Func<TrainingSession, TrainingSessionDto>> ToDtoExpression =
        session => new TrainingSessionDto
        {
            Id = session.Id.Value,
            TrainingId = session.TrainingId.Value,
            Status = session.Status.Name,
            Occurrences = session.Occurrences
                .OrderBy(occurrence => occurrence.Schedule.StartsAt)
                .Select(occurrence => new TrainingOccurrenceDto
                {
                    Id = occurrence.Id.Value,
                    StartsAt = occurrence.Schedule.StartsAt,
                    EndsAt = occurrence.Schedule.EndsAt
                })
                .ToList()
        };

    // Compiled once for the lifetime of the process: compilation is expensive enough that doing
    // it per call would be a poor trade for what is otherwise a field-by-field copy.
    private static readonly Func<TrainingSession, TrainingSessionDto> Compiled = ToDtoExpression.Compile();

    /// <summary>
    /// Maps a loaded session to its read model.
    /// </summary>
    /// <param name="trainingSession">The session to map.</param>
    /// <returns>The read model.</returns>
    public static TrainingSessionDto ToDto(this TrainingSession trainingSession) => Compiled(trainingSession);

    /// <summary>
    /// Maps a loaded occurrence to its read model.
    /// </summary>
    /// <param name="trainingOccurrence">The occurrence to map.</param>
    /// <returns>The read model.</returns>
    public static TrainingOccurrenceDto ToDto(this TrainingOccurrence trainingOccurrence)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrence);

        return new TrainingOccurrenceDto
        {
            Id = trainingOccurrence.Id.Value,
            StartsAt = trainingOccurrence.Schedule.StartsAt,
            EndsAt = trainingOccurrence.Schedule.EndsAt
        };
    }
}
