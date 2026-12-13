using System.Diagnostics.CodeAnalysis;
using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Identifies one occurrence of a training session.
/// </summary>
/// <remarks>
/// An occurrence is an entity inside its session, and it still has an identifier of its own: the
/// trainer's calendar, a reschedule and, later, an attendance all name one occurrence.
/// </remarks>
public sealed class TrainingOccurrenceId : EntityId<TrainingOccurrenceId>
{
    [SuppressMessage("Style", "IDE0051:Remove unused private members",
        Justification = "EntityId<T>.BuildFactory resolves this constructor with GetConstructor(..., NonPublic) and compiles it into the factory every Create and Generate call goes through. It is the only way an identifier is ever built; the analyzer cannot see a call that a compiled expression tree makes.")]
    private TrainingOccurrenceId(Guid value) : base(value)
    {
    }
}
