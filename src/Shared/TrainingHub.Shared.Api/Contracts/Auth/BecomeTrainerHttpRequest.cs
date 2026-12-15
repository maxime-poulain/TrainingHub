using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Api.Contracts.Auth;

/// <summary>
/// The body of <c>POST /Auth/become-trainer</c>: what a member's trainer starts with.
/// </summary>
/// <remarks>
/// The public name and the address visitors write to, which the trainer edits afterwards on their
/// profile (ADR 0126). The page that sends it fills both from the account, so a member who changes
/// nothing becomes a trainer under their own name and address. Bounded like
/// <c>EditTrainerHttpRequest</c>, the other path into a trainer's name; the address's shape is the
/// trainer's to judge (ADR 0043).
/// </remarks>
public sealed class BecomeTrainerHttpRequest
{
    /// <summary>The trainer's public first name.</summary>
    [Required]
    [StringLength(50, MinimumLength = 2)]
    public required string Firstname { get; init; }

    /// <summary>The trainer's public last name.</summary>
    [Required]
    [StringLength(50, MinimumLength = 2)]
    public required string Lastname { get; init; }

    /// <summary>
    /// The address visitors may write to, which need not be the one the account signs in with.
    /// </summary>
    [Required]
    public required string ContactEmail { get; init; }
}
