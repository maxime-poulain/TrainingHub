namespace TrainingHub.Shared.Application.Notifications;

/// <summary>
/// What a notice needs in order to reach somebody who runs the platform.
/// </summary>
/// <param name="EmailAddress">The address of the account.</param>
/// <param name="Language">The language the account reads in, or <see langword="null"/> when it stated none (ADR 0091).</param>
public sealed record AdministrationAccountDto(string EmailAddress, string? Language);

/// <summary>
/// Reads the accounts of the administration, for a notice addressed to it (ADR 0197).
/// </summary>
/// <remarks>
/// The boundary answers it, because it alone knows which role runs the platform (ADR 0051).
/// </remarks>
public interface IAdministrationAccountQuery
{
    /// <summary>Every account of the administration that has an address on file.</summary>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    Task<IReadOnlyList<AdministrationAccountDto>> GetAllAsync(CancellationToken cancellationToken = default);
}
