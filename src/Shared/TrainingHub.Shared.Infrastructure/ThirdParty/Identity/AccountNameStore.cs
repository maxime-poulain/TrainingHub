using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Accounts;

namespace TrainingHub.Shared.Infrastructure.ThirdParty.Identity;

/// <inheritdoc />
/// <remarks>
/// The language store's shape: a port into the Identity store, saving through that context rather
/// than through the unit of work, which owns the business store alone (ADR 0091, ADR 0126).
/// </remarks>
public sealed class AccountNameStore(TrainingIdentityDbContext identityContext) : IAccountNameStore
{
    /// <inheritdoc />
    public async Task SetAsync(Guid userId, string firstname, string lastname, CancellationToken cancellationToken = default)
    {
        var current = await identityContext.Set<AccountName>()
            .FirstOrDefaultAsync(name => name.UserId == userId, cancellationToken)
            .ConfigureAwait(false);

        if (current is null)
        {
            identityContext.Add(new AccountName(userId, firstname, lastname));
        }
        else
        {
            current.Rename(firstname, lastname);
        }

        await identityContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<AccountHolderName?> FindAsync(Guid userId, CancellationToken cancellationToken = default)
        => await identityContext.Set<AccountName>()
            .AsNoTracking()
            .Where(name => name.UserId == userId)
            .Select(name => new AccountHolderName(name.Firstname, name.Lastname))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, AccountHolderName>> FindManyAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userIds);

        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, AccountHolderName>();
        }

        return await identityContext.Set<AccountName>()
            .AsNoTracking()
            .Where(name => userIds.Contains(name.UserId))
            .ToDictionaryAsync(
                name => name.UserId,
                name => new AccountHolderName(name.Firstname, name.Lastname),
                cancellationToken)
            .ConfigureAwait(false);
    }
}
