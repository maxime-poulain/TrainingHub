using System.Diagnostics.CodeAnalysis;
using TrainingHub.Shared.Common;

namespace TrainingHub.Shared;

/// <summary>
/// Identifies an identity account.
/// </summary>
/// <remarks>
/// Declared in the kernel because an account belongs to no bounded context: the Catalog names the
/// account behind a trainer, Scheduling the one behind an enrollment, and neither may reference
/// the other to do so (ADR 0109, ADR 0112). It stays an opaque identifier — nothing about the
/// account travels with it.
/// </remarks>
public sealed class UserId : EntityId<UserId>
{
    [SuppressMessage("Style", "IDE0051:Remove unused private members",
        Justification = "EntityId<T>.BuildFactory resolves this constructor with GetConstructor(..., NonPublic) and compiles it into the factory every Create and Generate call goes through. It is the only way an identifier is ever built; the analyzer cannot see a call that a compiled expression tree makes.")]
    private UserId(Guid value) : base(value)
    {
    }
}
