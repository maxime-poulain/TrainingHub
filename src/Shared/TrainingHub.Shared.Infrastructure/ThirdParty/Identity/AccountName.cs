namespace TrainingHub.Shared.Infrastructure.ThirdParty.Identity;

/// <summary>
/// The name of the person behind an account.
/// </summary>
/// <remarks>
/// The fourth guest of the Identity store, in the mold of the language preference beside it: a fact
/// about the account rather than about a trainer, because an account is a member first and a
/// trainer only if it chose to be one (ADR 0126). One row per account, keyed by it, dying with it
/// by cascade. An account created before this table had its trainer's name copied in once, by the
/// migration that created it.
/// </remarks>
public sealed class AccountName
{
    /// <summary>
    /// Initializes the name of an account.
    /// </summary>
    /// <param name="userId">The account the name belongs to.</param>
    /// <param name="firstname">The holder's first name.</param>
    /// <param name="lastname">The holder's last name.</param>
    public AccountName(Guid userId, string firstname, string lastname)
    {
        UserId = userId;
        Firstname = firstname;
        Lastname = lastname;
    }

    /// <summary>The account this name belongs to, and the primary key: one name per account.</summary>
    public Guid UserId { get; }

    /// <summary>The holder's first name.</summary>
    public string Firstname { get; private set; }

    /// <summary>The holder's last name.</summary>
    public string Lastname { get; private set; }

    /// <summary>Replaces the name in place.</summary>
    /// <param name="firstname">The holder's first name.</param>
    /// <param name="lastname">The holder's last name.</param>
    public void Rename(string firstname, string lastname)
    {
        Firstname = firstname;
        Lastname = lastname;
    }
}
