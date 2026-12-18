using TrainingHub.Shared.Catalog.Application.Dtos.Trainer;
using TrainingHub.Shared.CQS;

namespace TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainers.GetPhoto;

/// <summary>
/// Asks for a trainer's photo by the trainer's identifier.
/// </summary>
/// <param name="trainerId">The trainer whose photo is wanted.</param>
/// <remarks>
/// By identifier rather than "mine", unlike the commands beside it, and answered for the caller's
/// own portrait alone: a colleague's is read through the catalog's anonymous portrait routes, while
/// something of theirs is on offer (ADR 0062, ADR 0153).
/// </remarks>
public sealed class GetTrainerPhotoByTrainerIdQuery(Guid trainerId) : IQuery<TrainerPhotoDto?>
{
    /// <summary>
    /// The trainer whose photo is wanted.
    /// </summary>
    public Guid TrainerId { get; init; } = trainerId;
}
