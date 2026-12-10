using TrainingHub.Shared.Application.CQS;
using TrainingHub.TrainingCatalog.Application.Dtos.Trainer;

namespace TrainingHub.DDDWithCqrs.Application.Features.Trainers.GetById;

/// <summary>
/// Asks for a trainer by id.
/// </summary>
public sealed class GetTrainerByIdQuery(Guid id) : IQuery<TrainerDto?>
{
    /// <summary>
    /// The identifier.
    /// </summary>
    public Guid Id { get; init; } = id;
}
