using System.Diagnostics.CodeAnalysis;
using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;

/// <summary>
/// Identifies a make-up: one request to catch up on one missed class.
/// </summary>
public sealed class MakeUpId : EntityId<MakeUpId>
{
    [SuppressMessage("Style", "IDE0051:Remove unused private members",
        Justification = "EntityId<T>.BuildFactory resolves this constructor with GetConstructor(..., NonPublic) and compiles it into the factory every Create and Generate call goes through. It is the only way an identifier is ever built; the analyzer cannot see a call that a compiled expression tree makes.")]
    private MakeUpId(Guid value) : base(value)
    {
    }
}
