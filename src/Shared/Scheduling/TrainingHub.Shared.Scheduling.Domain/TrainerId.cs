using System.Diagnostics.CodeAnalysis;
using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain;

/// <summary>
/// Identifies the trainer of the catalog who delivers a session.
/// </summary>
/// <remarks>
/// Scheduling's own identifier for a thing the Catalog owns, as <see cref="TrainingId"/> is: the
/// value is the Catalog's trainer identifier, the type is this context's, because one bounded
/// context never references another (ADR 0109, ADR 0112). A trainer is a role the Catalog models,
/// with a profile and a standing of its own, and every fact the Catalog publishes about one speaks
/// this identifier; the account behind it is an identity concern, and Scheduling names it with the
/// kernel's <c>UserId</c> only where an account acts (ADR 0120).
/// </remarks>
public sealed class TrainerId : EntityId<TrainerId>
{
    [SuppressMessage("Style", "IDE0051:Remove unused private members",
        Justification = "EntityId<T>.BuildFactory resolves this constructor with GetConstructor(..., NonPublic) and compiles it into the factory every Create and Generate call goes through. It is the only way an identifier is ever built; the analyzer cannot see a call that a compiled expression tree makes.")]
    private TrainerId(Guid value) : base(value)
    {
    }
}
