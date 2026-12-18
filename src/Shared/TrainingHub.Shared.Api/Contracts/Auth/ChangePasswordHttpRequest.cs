using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Api.Contracts.Auth;

/// <summary>
/// The body of <c>POST /Auth/change-password</c>: the caller's current password, and the one that
/// replaces it, typed twice.
/// </summary>
/// <remarks>
/// The account comes from the token, never from the body. The current password is what turns
/// "whoever holds the tab" into "whoever owns the account", as at the erasure (ADR 0159). No length
/// bounds: like <see cref="LoginHttpRequest"/>, a shape rule on a credential would answer a
/// malformed one differently from a wrong one, and the new password's length is Identity's to
/// judge (ADR 0156).
/// </remarks>
public sealed class ChangePasswordHttpRequest
{
    /// <summary>
    /// The account's current password — the proof that the person asking owns the account.
    /// </summary>
    [Required]
    public required string CurrentPassword { get; init; }

    /// <summary>
    /// The new password.
    /// </summary>
    [Required]
    public required string NewPassword { get; init; }

    /// <summary>
    /// The new password, typed again.
    /// </summary>
    [Required]
    public required string ConfirmNewPassword { get; init; }
}
