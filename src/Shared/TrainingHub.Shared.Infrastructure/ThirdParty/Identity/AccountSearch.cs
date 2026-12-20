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
    public async Task<IReadOnlyList<AccountMatchDto>> FindByNameAsync(
        string firstname, string lastname, int offset, int count, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(firstname) || string.IsNullOrWhiteSpace(lastname))
        {
            return [];
        }

        var first = firstname.Trim();
        var last = lastname.Trim();
        var matches =
            from name in identityContext.Set<AccountName>().AsNoTracking()
            join account in identityContext.Users.AsNoTracking() on name.UserId equals account.Id
            where name.Firstname == first && name.Lastname == last && account.Email != null && account.Email != ""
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
}
