using TrainingHub.Shared.Application.Accounts;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

/// <summary>Both application fixtures read current participant names and account existence from the same directory.</summary>
public sealed class RosterAccounts : IAccountNameStore, IAccountSearch
{
    private readonly Dictionary<Guid, AccountHolderName> _names = [];

    /// <summary>Register a participant with a name.</summary>
    public void Register(Guid userId, string first, string last) => _names[userId] = new AccountHolderName(first, last);

    /// <summary>End access to the account without consuming an erasure notification in Scheduling.</summary>
    public void Erase(Guid userId) => _names.Remove(userId);

    /// <inheritdoc />
    public Task<bool> ExistsAsync(Guid userId, CancellationToken cancellationToken)
        => Task.FromResult(_names.ContainsKey(userId));

    /// <inheritdoc />
    public Task<AccountHolderName?> FindAsync(Guid userId, CancellationToken cancellationToken = default)
        => Task.FromResult(_names.GetValueOrDefault(userId));

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, AccountHolderName>> FindManyAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyDictionary<Guid, AccountHolderName>>(
            userIds.Where(_names.ContainsKey).ToDictionary(userId => userId, userId => _names[userId]));

    /// <inheritdoc />
    public Task SetAsync(Guid userId, string firstname, string lastname, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Scheduling never names an account.");

    /// <inheritdoc />
    public Task<IReadOnlyList<AccountNameMatchDto>> FindNamesAsync(
        string firstname, string lastname, int offset, int count, CancellationToken cancellationToken)
        => throw new NotSupportedException("The selected participant is already known.");

    /// <inheritdoc />
    public Task<IReadOnlyList<AccountMatchDto>> FindByNameAsync(
        string firstname, string lastname, int offset, int count, CancellationToken cancellationToken)
        => throw new NotSupportedException("The selected participant is already known.");
}
