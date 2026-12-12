using TrainingHub.Shared.Catalog.Application.Dtos.Trainer;
using TrainingHub.Shared.CQS;

namespace TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainers.GetById;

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
