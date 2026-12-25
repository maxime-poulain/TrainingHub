using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Catalog.Application.Development;
using TrainingHub.Shared.Catalog.Infrastructure.Extensions;

namespace TrainingHub.Shared.Catalog.Infrastructure.Development;

/// <summary>
/// Opens development accounts through Identity, as the written catalog's seeder does (ADR 0219).
/// </summary>
public sealed class DevelopmentAccounts(
    UserManager<IdentityUser<Guid>> userManager,
    IAccountNameStore accountNames,
    IConfiguration configuration) : IDevelopmentAccounts
{
    /// <inheritdoc />
    public async Task<Guid> OpenAsync(GeneratedTrainer trainer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainer);

        var password = configuration[DevelopmentSeedExtensions.PasswordConfigurationKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                $"Configure {DevelopmentSeedExtensions.PasswordConfigurationKey} to create development accounts.");
        }

        // Confirmed at birth: nobody reads this mailbox, and an unverified trainer publishes
        // nothing (ADR 0090).
        var user = new IdentityUser<Guid> { UserName = trainer.Username, Email = trainer.Email, EmailConfirmed = true };

        var account = await userManager.CreateAsync(user, password);
        if (!account.Succeeded)
        {
            throw new InvalidOperationException(
                $"The development account '{trainer.Username}' was refused: "
                + string.Join(", ", account.Errors.Select(error => error.Description)));
        }

        await accountNames.SetAsync(user.Id, trainer.Firstname, trainer.Lastname, cancellationToken);

        return user.Id;
    }
}
