using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Api.Contracts.Auth;

/// <summary>
/// The body of <c>POST /Auth/register</c>: a member's account to open, and the name of the person
/// behind it.
/// </summary>
/// <remarks>
/// An account is a member: it follows trainings. Offering them is a choice made afterwards, through
/// <c>POST /Auth/become-trainer</c>, so this body carries nothing a trainer needs (ADR 0126).
/// <para>
/// It lived beside <c>AuthControllerBase</c> until ADR 0042, unnamed as a contract and therefore
/// invisible to the rule that keeps contracts on the boundary — while being as published as any
/// of them, in the generated client and consumed by the Blazor front.
/// </para>
/// <para>
/// The name is bounded here, exactly as <c>EditTrainerHttpRequest</c> bounds it, so that the name an
/// account starts with is one a trainer could carry. What is deliberately absent is any check on
/// the shape of <see cref="Email"/>: .NET's <c>[EmailAddress]</c> and the domain's validator
/// disagree in both directions, so the boundary declares presence and lets whoever owns a rule
/// about the address judge it (ADR 0043).
/// </para>
/// </remarks>
public sealed class RegisterHttpRequest
{
    /// <summary>
    /// The username of the new user.
    /// </summary>
    [Required]
    public required string Username { get; init; }

    /// <summary>
    /// The email address of the new user, the one every notice is sent to.
    /// </summary>
    [Required]
    public required string Email { get; init; }

    /// <summary>
    /// The password for the new user.
    /// </summary>
    [Required]
    public required string Password { get; init; }

    /// <summary>
    /// The confirmation of the password.
    /// </summary>
    [Required]
    public required string ConfirmPassword { get; init; }

    /// <summary>
    /// The first name of the new user, recorded on the account.
    /// </summary>
    [Required]
    [StringLength(50, MinimumLength = 2)]
    public required string Firstname { get; init; }

    /// <summary>
    /// The last name of the new user, recorded like the first.
    /// </summary>
    [Required]
    [StringLength(50, MinimumLength = 2)]
    public required string Lastname { get; init; }
}
