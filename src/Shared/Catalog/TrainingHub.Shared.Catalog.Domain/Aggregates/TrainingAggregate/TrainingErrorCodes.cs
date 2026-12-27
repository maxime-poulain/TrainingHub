using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;

/// <summary>
/// Everything that can go wrong with a training, named by the aggregate that owns the rule.
/// </summary>
/// <remarks>
/// These used to be declared in the shared kernel, next to <see cref="ErrorCode"/> itself, which put
/// the words "duplicate title" in a project whose whole purpose is to know no business. They live
/// here now, beside the invariants that raise them.
/// </remarks>
public static class TrainingErrorCodes
{
    /// <summary>The title is empty, or longer than the aggregate allows.</summary>
    public static readonly ErrorCode InvalidTitle = new("Training.InvalidTitle");

    /// <summary>This trainer already has a training under that title.</summary>
    public static readonly ErrorCode DuplicateTitle = new("Training.DuplicateTitle");

    /// <summary>This trainer already publishes as many trainings as the catalog allows.</summary>
    public static readonly ErrorCode CatalogFull = new("Training.CatalogFull");

    /// <summary>The description is empty, or longer than the aggregate allows.</summary>
    public static readonly ErrorCode InvalidDescription = new("Training.InvalidDescription");

    /// <summary>The prerequisites are empty, or longer than the aggregate allows.</summary>
    public static readonly ErrorCode InvalidPrerequisites = new("Training.InvalidPrerequisites");

    /// <summary>The acquired skills are empty, or longer than the aggregate allows.</summary>
    public static readonly ErrorCode InvalidAcquiredSkills = new("Training.InvalidAcquiredSkills");

    /// <summary>The topic named by the caller is not one of the sixteen the domain knows.</summary>
    public static readonly ErrorCode InvalidTopic = new("Training.InvalidTopic");

    /// <summary>The transfer names the current owner as the recipient (ADR 0036).</summary>
    public static readonly ErrorCode TransferToSelf = new("Training.TransferToSelf");

    /// <summary>
    /// The recipient already publishes as many trainings as the catalog allows. Distinct from
    /// <see cref="CatalogFull"/> on purpose: "delete one of yours" and "pick another colleague"
    /// are different instructions to a caller (ADR 0015, ADR 0036).
    /// </summary>
    public static readonly ErrorCode RecipientCatalogFull = new("Training.RecipientCatalogFull");

    /// <summary>The transfer names a recipient no trainer answers to (ADR 0036).</summary>
    public static readonly ErrorCode UnknownRecipient = new("Training.UnknownRecipient");

    /// <summary>The training is already offered to the public, so publishing it changes nothing.</summary>
    public static readonly ErrorCode AlreadyPublished = new("Training.AlreadyPublished");

    /// <summary>The training is already a draft, so unpublishing it changes nothing.</summary>
    public static readonly ErrorCode AlreadyUnpublished = new("Training.AlreadyUnpublished");

    /// <summary>
    /// The trainer is under sanction and may not grow what the public can see (ADR 0050).
    /// </summary>
    public static readonly ErrorCode TrainerSuspended = new("Training.TrainerSuspended");

    /// <summary>
    /// The recipient of a transfer is under sanction. Distinct from <see cref="TrainerSuspended"/>
    /// for the reason <see cref="RecipientCatalogFull"/> is distinct from
    /// <see cref="CatalogFull"/>: "your account is suspended" and "theirs is" send a caller to
    /// different places (ADR 0015).
    /// </summary>
    public static readonly ErrorCode RecipientSuspended = new("Training.RecipientSuspended");

    /// <summary>
    /// The trainer's account has not verified its email address, and may not grow what the
    /// public can see until it does (ADR 0090).
    /// </summary>
    public static readonly ErrorCode TrainerUnverified = new("Training.TrainerUnverified");

    /// <summary>
    /// The recipient of a transfer has not verified their email address. Distinct from
    /// <see cref="TrainerUnverified"/> for the reason <see cref="RecipientSuspended"/> is
    /// distinct from <see cref="TrainerSuspended"/>: "verify your address" and "they have not
    /// verified theirs" send a caller to different places (ADR 0015).
    /// </summary>
    public static readonly ErrorCode RecipientUnverified = new("Training.RecipientUnverified");

    /// <summary>The training is already withheld, so withholding it changes nothing.</summary>
    public static readonly ErrorCode AlreadyWithheld = new("Training.AlreadyWithheld");

    /// <summary>The training is not withheld, so there is nothing to release.</summary>
    public static readonly ErrorCode NotWithheld = new("Training.NotWithheld");

    /// <summary>
    /// The training was taken out of public view by the administration, and its owner cannot put it
    /// back. This is the refusal the third state exists to produce (ADR 0052) — and the one a
    /// trainer will actually meet, which is why it names the state and not the policy behind it.
    /// </summary>
    public static readonly ErrorCode Withheld = new("Training.Withheld");

    /// <summary>
    /// The training is still published, and its owner deletes only a draft,
    /// so that nothing a visitor reads is one call from gone (ADR 0151).
    /// </summary>
    public static readonly ErrorCode StillPublished = new("Training.StillPublished");

    /// <summary>
    /// A training that is published, or about to be, lacks something a visitor reads: its
    /// description, its prerequisites, its acquired skills or a topic (ADR 0226). One error per
    /// missing part, so a trainer learns about all of them at once.
    /// </summary>
    public static readonly ErrorCode Incomplete = new("Training.Incomplete");

    /// <summary>
    /// A training was withheld without saying why, which leaves its owner nothing to act on
    /// (ADR 0052).
    /// </summary>
    public static readonly ErrorCode WithholdingReasonEmpty = new("Training.WithholdingReasonEmpty");

    /// <summary>The reason given for withholding is longer than the field can hold.</summary>
    public static readonly ErrorCode WithholdingReasonTooLong = new("Training.WithholdingReasonTooLong");

    /// <summary>
    /// The indicative price is negative, above the ceiling, or finer than the cent (ADR 0125).
    /// </summary>
    public static readonly ErrorCode InvalidIndicativePrice = new("Training.InvalidIndicativePrice");

    /// <summary>The indicative price carries a VAT rate Belgium does not apply (ADR 0125).</summary>
    public static readonly ErrorCode UnknownVatRate = new("Training.UnknownVatRate");
}
