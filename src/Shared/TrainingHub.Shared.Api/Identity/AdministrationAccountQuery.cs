using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;

namespace TrainingHub.Shared.Api.Identity;

/// <inheritdoc />
/// <remarks>
/// It lives at the boundary because it names the role that makes an account the administration's,
/// which no inner layer may (ADR 0051).
/// </remarks>
/// <param name="identityContext">The Identity store.</param>
public sealed class AdministrationAccountQuery(TrainingIdentityDbContext identityContext) : IAdministrationAccountQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<AdministrationAccountDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await (from user in identityContext.Users
               join membership in identityContext.UserRoles on user.Id equals membership.UserId
               join role in identityContext.Roles on membership.RoleId equals role.Id
               where role.Name == IdentityRoles.Administrator && user.Email != null && user.Email != ""
               orderby user.Email
               select new AdministrationAccountDto(
                   user.Email!,
                   identityContext.Set<AccountLanguage>()
                       .Where(preference => preference.UserId == user.Id)
                       .Select(preference => preference.Language)
                       .FirstOrDefault()))
            .AsNoTracking()
            .ToListAsync(cancellationToken);
}
