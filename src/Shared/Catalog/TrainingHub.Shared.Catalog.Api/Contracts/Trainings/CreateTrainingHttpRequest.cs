using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Catalog.Api.Contracts.Trainings;

/// <summary>
/// The body of <c>POST /Training</c>.
/// </summary>
/// <remarks>
/// No trainer identifier: a training is always created for the caller, resolved from the
/// <c>trainer_id</c> claim. No training identifier either — the API does not let a client choose
/// the identity of a resource it is creating; each stack mints one on its own side.
/// <para>
/// See <see cref="Trainers.EditTrainerHttpRequest"/> for why the constraints are attributes and
/// what they are, and are not, meant to decide.
/// </para>
/// </remarks>
public sealed class CreateTrainingHttpRequest
{
    /// <summary>
    /// The training's title, as the caller sent it. Bounds are enforced by the value object,
    /// not here.
    /// </summary>
    [Required]
    [StringLength(100, MinimumLength = 5)]
    public string Title { get; init; } = null!;

    /// <summary>
    /// Names of the topics the training covers, resolved against the closed set by the
    /// application layer — which is also what rejects a name that matches nothing. A draft may have
    /// none yet; publishing asks for at least one, and that is the domain's question (ADR 0226).
    /// </summary>
    [Required]
    public List<string> Topics { get; init; } = [];

    /// <summary>
    /// The training's description, or <see langword="null"/> while a draft has none.
    /// </summary>
    [StringLength(500)]
    public string? Description { get; init; }

    /// <summary>
    /// What a participant needs beforehand, or <see langword="null"/> while a draft does not say.
    /// </summary>
    [StringLength(500)]
    public string? Prerequisites { get; init; }

    /// <summary>
    /// What a participant leaves with, or <see langword="null"/> while a draft does not say.
    /// </summary>
    [StringLength(500)]
    public string? AcquiredSkills { get; init; }

    /// <summary>
    /// What the training usually costs, as the trainer suggests it, or <see langword="null"/> to
    /// suggest nothing.
    /// </summary>
    public IndicativePriceHttpRequest? IndicativePrice { get; init; }

    /// <summary>
    /// Where the training starts: <c>Draft</c>, which needs a title alone, or <c>Published</c>,
    /// which is also what an absent status means.
    /// </summary>
    /// <remarks>
    /// The two states a trainer chooses between. <c>Withheld</c> is the administration's word, so
    /// it is refused here with every other name (ADR 0052, ADR 0226).
    /// </remarks>
    [AllowedValues(null, "Draft", "Published")]
    public string? Status { get; init; }
}
