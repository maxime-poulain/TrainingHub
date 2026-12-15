namespace TrainingHub.Shared.Api.Contracts.Auth;

/// <summary>
/// The body of <c>GET /Auth/me</c>: the calling member's own account.
/// </summary>
/// <remarks>
/// What a member who is nobody's trainer has to read about themselves, and the address a member's
/// registration answers in <c>Location</c> (ADR 0126). A trainer's profile stays at
/// <c>/Trainer/me</c>; this says only whether there is one.
/// </remarks>
public sealed class AccountHttpResponse
{
    /// <summary>The account's identifier.</summary>
    public required Guid Id { get; init; }

    /// <summary>The name the account signs in with.</summary>
    public required string Username { get; init; }

    /// <summary>The account's email address.</summary>
    public required string Email { get; init; }

    /// <summary>Whether the account has proved it owns its address (ADR 0090).</summary>
    public required bool EmailVerified { get; init; }

    /// <summary>
    /// The holder's first name, or <see langword="null"/> for an account that never stated one.
    /// </summary>
    public string? Firstname { get; init; }

    /// <summary>The holder's last name, or <see langword="null"/> like the first.</summary>
    public string? Lastname { get; init; }

    /// <summary>Whether the account also offers trainings.</summary>
    public required bool IsTrainer { get; init; }
}
