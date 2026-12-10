using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainerAggregate;

/// <summary>
/// Everything that can go wrong with a trainer, named by the aggregate that owns the rule.
/// </summary>
public static class TrainerErrorCodes
{
    /// <summary>The address is not one this domain accepts.</summary>
    public static readonly ErrorCode InvalidEmail = new("Trainer.InvalidEmail");

    /// <summary>The first name is not between two and fifty characters, once trimmed.</summary>
    public static readonly ErrorCode InvalidFirstname = new("Trainer.InvalidFirstname");

    /// <summary>The last name is not between two and fifty characters, once trimmed.</summary>
    public static readonly ErrorCode InvalidLastname = new("Trainer.InvalidLastname");

    /// <summary>A bio was supplied, and it is blank.</summary>
    public static readonly ErrorCode BioEmpty = new("Trainer.BioEmpty");

    /// <summary>The bio is longer than the five hundred characters the aggregate allows.</summary>
    public static readonly ErrorCode BioExceeds500Characters = new("Trainer.BioExceeds500Characters");

    /// <summary>An upload arrived with no bytes in it.</summary>
    public static readonly ErrorCode PhotoEmpty = new("Trainer.PhotoEmpty");

    /// <summary>The photo is larger than the aggregate accepts.</summary>
    public static readonly ErrorCode PhotoTooLarge = new("Trainer.PhotoTooLarge");

    /// <summary>The photo is not one of the image formats this domain publishes.</summary>
    public static readonly ErrorCode PhotoFormatNotSupported = new("Trainer.PhotoFormatNotSupported");

    /// <summary>
    /// The bytes are a supported image, but not the one the caller said they were sending.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="PhotoFormatNotSupported"/> on purpose: this one tells a caller
    /// their upload is fine and their <c>Content-Type</c> is wrong, which is a different fix.
    /// </remarks>
    public static readonly ErrorCode PhotoContentMismatch = new("Trainer.PhotoContentMismatch");

    /// <summary>
    /// The bytes carry a supported signature and do not decode into an image.
    /// </summary>
    /// <remarks>
    /// A third refusal beside the two above, and a narrow one: the first eight bytes say PNG and
    /// the rest is not a PNG. Only something that decodes the image can find this — the signature
    /// check cannot — so the code arrives with the sanitization ADR 0063 introduced, and it means
    /// "your file is damaged" rather than "your file is the wrong kind".
    /// </remarks>
    public static readonly ErrorCode PhotoUnreadable = new("Trainer.PhotoUnreadable");

    /// <summary>The trainer is already under sanction, so suspending them changes nothing.</summary>
    public static readonly ErrorCode AlreadySuspended = new("Trainer.AlreadySuspended");

    /// <summary>The trainer is not under sanction, so there is nothing to lift.</summary>
    public static readonly ErrorCode NotSuspended = new("Trainer.NotSuspended");

    /// <summary>
    /// A suspension was asked for without saying why, which is what a suspended trainer most needs
    /// to be told (ADR 0052).
    /// </summary>
    public static readonly ErrorCode SuspensionReasonEmpty = new("Trainer.SuspensionReasonEmpty");

    /// <summary>The reason given for a suspension is longer than the field can hold.</summary>
    public static readonly ErrorCode SuspensionReasonTooLong = new("Trainer.SuspensionReasonTooLong");
}
