namespace TrainingHub.Shared.Application.Accounts;

/// <summary>
/// Records and reads the name of the person behind an account.
/// </summary>
/// <remarks>
/// <para>
/// An account is a member before it is anything else, and a member who never offers a training has
/// no trainer to carry a name (ADR 0126). The name belongs to the account, so it lives in the
/// Identity store beside the language preference, and is declared here for the reason that store's
/// port is: the unit of work does not own the Identity store, and the callers sit above the
/// infrastructure — the registration that states it, and the read that answers it.
/// </para>
/// <para>
/// The caller has already bounded both parts — the registration contract does it at the boundary —
/// so nothing is validated here. A trainer's public name is the Catalog's <c>Trainer</c>, which
/// starts from this one and is edited on its own.
/// </para>
/// </remarks>
public interface IAccountNameStore
{
    /// <summary>Records the account holder's name, replacing any earlier one.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="firstname">The holder's first name.</param>
    /// <param name="lastname">The holder's last name.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    Task SetAsync(Guid userId, string firstname, string lastname, CancellationToken cancellationToken = default);

    /// <summary>Reads the account holder's name.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The name, or <see langword="null"/> when the account states none.</returns>
    Task<AccountHolderName?> FindAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Reads the names of several accounts at once, for a list that shows them.</summary>
    /// <param name="userIds">The accounts.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The name of each account that states one, by account; an account that states none is absent.</returns>
    Task<IReadOnlyDictionary<Guid, AccountHolderName>> FindManyAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The name of the person behind an account, as they gave it when registering.
/// </summary>
/// <param name="Firstname">Their first name.</param>
/// <param name="Lastname">Their last name.</param>
public sealed record AccountHolderName(string Firstname, string Lastname);
