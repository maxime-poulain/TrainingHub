using System.Diagnostics.CodeAnalysis;
using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

/// <summary>
/// Identifies an answer the administration removed. Its value is the one of the report that led to the removal.
/// </summary>
public sealed class RemovedAnswerId : EntityId<RemovedAnswerId>
{
    [SuppressMessage("Style", "IDE0051:Remove unused private members",
        Justification = "EntityId<T>.BuildFactory resolves this constructor with GetConstructor(..., NonPublic) and compiles it into the factory every Create and Generate call goes through. It is the only way an identifier is ever built; the analyzer cannot see a call that a compiled expression tree makes.")]
    private RemovedAnswerId(Guid value) : base(value)
    {
    }
}
