namespace TrainingHub.Shared.TrainingCatalog.Api.TrainingCatalog.Http.Trainers;

/// <summary>
/// A trainer as the API publishes it.
/// </summary>
/// <remarks>
/// Distinct from the application layer's <c>TrainerDto</c>, which both stacks read from the
/// database. That one is a read model, free to gain a column or drop one; this one is a promise
/// made to callers.
/// <para>
/// No version property: the aggregate's row version leaves in the <c>ETag</c> header, which is
/// where a transport concern belongs. <c>TrainerDto</c> used to carry it under a
/// <c>[JsonIgnore]</c> precisely because it doubled as a response body; now that it no longer
/// does, the attribute is gone with the coupling that required it.
/// </para>
/// </remarks>
public sealed class TrainerHttpResponse
{
    /// <summary>
    /// The identifier.
    /// </summary>
    public required Guid Id { get; init; }

    /// <summary>
    /// The trainer's first name.
    /// </summary>
    public required string Firstname { get; init; }

    /// <summary>
    /// The trainer's last name.
    /// </summary>
    public required string Lastname { get; init; }

    /// <summary>
    /// The address at which the trainer wishes to be contacted, which is not the email of their
    /// identity account.
    /// </summary>
    public required string ContactEmail { get; init; }

    /// <summary>
    /// The trainer's bio, or <see langword="null"/> when none was provided.
    /// </summary>
    public string? Bio { get; init; }

    /// <summary>
    /// Identifies the trainer's photo, or <see langword="null"/> when they have none.
    /// </summary>
    /// <remarks>
    /// The photo itself is at <c>GET /Trainer/{id}/photo</c>, which is cached hard because the
    /// bytes under it never change. This value does change on every replacement, so a client that
    /// appends it to that address gets the new portrait instead of the one it already has.
    /// </remarks>
    public Guid? PhotoId { get; init; }

    /// <summary>Where the trainer stands: <c>Active</c> or <c>Suspended</c>.</summary>
    /// <remarks>
    /// This contract answers <c>GET /Trainer/me</c>, so the only person who reads it is the trainer
    /// it describes. That is what makes publishing their standing here a different thing from the
    /// administration's listing, which reads everybody's (ADR 0055, ADR 0057).
    /// </remarks>
    public required string Status { get; init; }

    /// <summary>
    /// Whether the account behind this trainer has proven its email address.
    /// </summary>
    /// <remarks>
    /// Composed at the boundary rather than read off <c>TrainerDto</c>: the fact is a column of
    /// the Identity store, not of the trainer, and the application read models deliberately do
    /// not know it — the controller asks the same boundary reader the create policy consults and
    /// stitches the answer in here (ADR 0090). Published on this contract for the standing's
    /// reason: the only reader is the trainer it describes, and the browser needs the bit to say
    /// what the catalog door will refuse before the trainer walks into a 403 (ADR 0057).
    /// </remarks>
    public required bool IsEmailVerified { get; init; }

    /// <summary>
    /// Why the trainer was suspended, or <see langword="null"/> when they are not.
    /// </summary>
    /// <remarks>
    /// The administrator's own words, unedited. A product that sanctions somebody should be able to
    /// tell them why itself, rather than leaving an email they may never have received as the only
    /// account of the decision (ADR 0053).
    /// </remarks>
    public string? SuspensionReason { get; init; }
}
