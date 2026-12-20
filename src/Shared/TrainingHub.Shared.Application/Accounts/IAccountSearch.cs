namespace TrainingHub.Shared.Application.Accounts;

/// <summary>Accounts whose holders stated both names, in stable batches.</summary>
public interface IAccountSearch
{
    /// <summary>Whether the selected account still exists when its history is requested.</summary>
    Task<bool> ExistsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Finds namesakes in account ID order without reading any contact details.</summary>
    Task<IReadOnlyList<AccountNameMatchDto>> FindNamesAsync(
        string firstname, string lastname, int offset, int count, CancellationToken cancellationToken);

    /// <summary>Finds namesakes, with an address to distinguish them.</summary>
    Task<IReadOnlyList<AccountMatchDto>> FindByNameAsync(
        string firstname, string lastname, int offset, int count, CancellationToken cancellationToken);
}

/// <summary>Only the current name and the account it identifies.</summary>
public sealed class AccountNameMatchDto
{
    /// <summary>The Identity account.</summary>
    public required Guid UserId { get; init; }

    /// <summary>The first name as stated.</summary>
    public required string Firstname { get; init; }

    /// <summary>The last name as stated.</summary>
    public required string Lastname { get; init; }
}

/// <summary>One current account matching both names.</summary>
public sealed class AccountMatchDto
{
    /// <summary>The Identity account.</summary>
    public required Guid UserId { get; init; }

    /// <summary>The first name as stated.</summary>
    public required string Firstname { get; init; }

    /// <summary>The last name as stated.</summary>
    public required string Lastname { get; init; }

    /// <summary>The address that distinguishes namesakes.</summary>
    public required string Email { get; init; }
}
