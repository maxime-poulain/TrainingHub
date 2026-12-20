using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Accounts;

namespace TrainingHub.Shared.Infrastructure.ThirdParty.Identity;

/// <inheritdoc />
public sealed class AccountSearch(TrainingIdentityDbContext identityContext) : IAccountSearch
{
    /// <inheritdoc />
    public Task<bool> ExistsAsync(Guid userId, CancellationToken cancellationToken)
        => identityContext.Users.AnyAsync(user => user.Id == userId, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<AccountNameMatchDto>> FindNamesAsync(
        string firstname, string lastname, int offset, int count, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(firstname) || string.IsNullOrWhiteSpace(lastname))
        {
            return [];
        }

        // The name row is keyed by account and disappears with it. An address is irrelevant here.
        return await MatchingNames(firstname, lastname)
            .OrderBy(name => name.UserId)
            .Skip(offset).Take(count)
            .Select(name => new AccountNameMatchDto
            {
                UserId = name.UserId,
                Firstname = name.Firstname,
                Lastname = name.Lastname
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AccountMatchDto>> FindByNameAsync(
        string firstname, string lastname, int offset, int count, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(firstname) || string.IsNullOrWhiteSpace(lastname))
        {
            return [];
        }

        var matches =
            from name in MatchingNames(firstname, lastname)
            join account in identityContext.Users.AsNoTracking() on name.UserId equals account.Id
            where account.Email != null && account.Email != ""
            orderby account.Email, account.Id
            select new AccountMatchDto
            {
                UserId = account.Id,
                Firstname = name.Firstname,
                Lastname = name.Lastname,
                Email = account.Email!
            };

        return await matches.Skip(offset).Take(count).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    private IQueryable<AccountName> MatchingNames(string firstname, string lastname)
    {
        var first = firstname.Trim();
        var last = lastname.Trim();
        return identityContext.Set<AccountName>().AsNoTracking()
            .Where(name => name.Firstname == first && name.Lastname == last);
    }
}
