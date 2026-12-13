using System.Diagnostics.CodeAnalysis;
using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain;

/// <summary>
/// Identifies the training of the catalog a session delivers.
/// </summary>
/// <remarks>
/// Scheduling's own identifier for a thing the Catalog owns. A session holds the training by value
/// and never by reference: one bounded context never references another (ADR 0109), so the
/// Catalog's <c>TrainingId</c> is out of reach here on purpose, and this type is what the reference
/// is written with (ADR 0112).
/// </remarks>
public sealed class TrainingId : EntityId<TrainingId>
{
    [SuppressMessage("Style", "IDE0051:Remove unused private members",
        Justification = "EntityId<T>.BuildFactory resolves this constructor with GetConstructor(..., NonPublic) and compiles it into the factory every Create and Generate call goes through. It is the only way an identifier is ever built; the analyzer cannot see a call that a compiled expression tree makes.")]
    private TrainingId(Guid value) : base(value)
    {
    }
}
