using TrainingHub.Shared.CQS;
using TrainingHub.Shared.TrainingCatalog.Application.Dtos.Training;

namespace TrainingHub.DDDWithCqrs.TrainingCatalog.Application.Features.Trainings.GetById;

/// <summary>
/// Asks for a training by id.
/// </summary>
public sealed class GetTrainingByIdQuery(Guid id) : IQuery<TrainingDto?>
{
    /// <summary>
    /// The identifier.
    /// </summary>
    public Guid Id { get; } = id;
}
