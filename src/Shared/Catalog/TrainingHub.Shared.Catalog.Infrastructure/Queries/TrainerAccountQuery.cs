using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using Microsoft.EntityFrameworkCore;

namespace TrainingHub.Shared.Catalog.Infrastructure.Queries;

/// <inheritdoc />
/// <remarks>
/// For a notice, read the trainer from <see cref="TrainingContext"/> and the address from
/// <see cref="TrainingIdentityDbContext"/>. Participant history asks only for the account IDs
/// behind the page's authors so it can resolve their current names without reading any addresses.
/// </remarks>
public sealed class TrainerAccountQuery(
    TrainingContext trainingContext,
    TrainingIdentityDbContext identityContext)
    : ITrainerAccountQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, Guid>> FindAccountIdsAsync(
        IReadOnlyCollection<Guid> trainerIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trainerIds);
        var ids = trainerIds.Where(id => id != Guid.Empty).Distinct().Select(TrainerId.Create).ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, Guid>();
        }

        return await trainingContext.Trainers.AsNoTracking()
            .Where(trainer => ids.Contains(trainer.Id))
            .Select(trainer => new { trainer.Id, trainer.UserId })
            .ToDictionaryAsync(trainer => trainer.Id.Value, trainer => trainer.UserId.Value, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TrainerAccountDto?> GetByTrainerIdAsync(Guid trainerId, CancellationToken cancellationToken = default)
    {
        var id = TrainerId.Create(trainerId);

        var trainer = await trainingContext.Trainers
            .AsNoTracking()
            .Where(candidate => candidate.Id == id)
            .Select(candidate => new
            {
                candidate.UserId,
                candidate.Name.Firstname,
                candidate.Name.Lastname,
            })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (trainer is null)
        {
            return null;
        }

        var userId = trainer.UserId.Value;

        // The address and the language in one projection: a notice needs both, and they are two
        // columns of the same store (ADR 0091). The preference is an outer join because an account
        // that never chose one still has to be written to.
        var account = await identityContext.Users
            .AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new
            {
                user.Email,
                Language = identityContext.Set<AccountLanguage>()
                    .Where(preference => preference.UserId == user.Id)
                    .Select(preference => preference.Language)
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return account is null || string.IsNullOrWhiteSpace(account.Email)
            ? null
            : new TrainerAccountDto(account.Email, trainer.Firstname, trainer.Lastname, account.Language);
    }
}
