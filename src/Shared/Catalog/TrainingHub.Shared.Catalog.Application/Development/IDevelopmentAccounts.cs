namespace TrainingHub.Shared.Catalog.Application.Development;

/// <summary>
/// Opens the accounts behind made-up trainers (ADR 0219).
/// </summary>
public interface IDevelopmentAccounts
{
    /// <summary>
    /// Opens an account whose address is already confirmed, with the holder's name, and with the
    /// password the development configuration names.
    /// </summary>
    /// <param name="trainer">The person the account is for.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The identifier of the account.</returns>
    /// <exception cref="InvalidOperationException">
    /// The configuration names no password, or the account store refused the account.
    /// </exception>
    Task<Guid> OpenAsync(GeneratedTrainer trainer, CancellationToken cancellationToken = default);
}
