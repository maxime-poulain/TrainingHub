using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Catalog.Api.Contracts.Trainings;

/// <summary>
/// The body of <c>PUT /Training/{trainingId}</c>: the new state of the training.
/// </summary>
/// <remarks>
/// The training being edited travels in the route and the expected version in <c>If-Match</c>;
/// neither belongs in the body. The CQRS <c>EditTrainingCommand</c> used to hold both as
/// <c>[JsonIgnore]</c> properties with public setters, assigned by the controller after model
/// binding — the mapping now composes them explicitly instead.
/// <para>
/// See <see cref="Trainers.EditTrainerHttpRequest"/> for why the constraints are attributes and
/// what they are, and are not, meant to decide.
/// </para>
/// </remarks>
public sealed class EditTrainingHttpRequest
{
    /// <summary>
    /// The training's title, as the caller sent it. Bounds are enforced by the value object,
    /// not here.
    /// </summary>
    [Required]
    [StringLength(100, MinimumLength = 5)]
    public string Title { get; init; } = null!;

    /// <summary>
    /// The complete set of topics after the edit: topics are replaced, not merged. A draft may have
    /// none.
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
    /// Where the training stands once it is saved: <c>Draft</c>, <c>Published</c>, or where it
    /// already stands when the status is absent.
    /// </summary>
    /// <remarks>
    /// Saving and moving are one operation here, so a trainer who publishes from the form never
    /// publishes the former content, and one who takes a training back to a draft keeps the changes
    /// in progress. Either both happen or neither does (ADR 0226).
    /// </remarks>
    [AllowedValues(null, "Draft", "Published")]
    public string? Status { get; init; }
}
