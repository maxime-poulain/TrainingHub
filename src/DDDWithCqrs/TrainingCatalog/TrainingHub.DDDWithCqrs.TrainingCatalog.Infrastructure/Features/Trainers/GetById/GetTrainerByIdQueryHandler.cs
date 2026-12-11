using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.TrainingCatalog.Application.Features.Trainers.GetById;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.TrainingCatalog.Application.Dtos.Trainer;
using TrainingHub.Shared.TrainingCatalog.Application.Projections;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.TrainingCatalog.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.TrainingCatalog.Infrastructure.Features.Trainers.GetById;

/// <summary>
/// Answers <see cref="GetTrainerByIdQuery"/>.
/// </summary>
public sealed class GetTrainerByIdQueryHandler(TrainingContext trainingContext)
    : IQueryHandler<GetTrainerByIdQuery, TrainerDto?>
{
    /// <summary>
    /// Answers the query.
    /// </summary>
    public async ValueTask<TrainerDto?> Handle(GetTrainerByIdQuery request, CancellationToken cancellationToken)
    {
        var trainerId = TrainerId.Create(request.Id);

        return await trainingContext.Trainers
            .Where(trainer => trainer.Id == trainerId)
            .Select(TrainerProjections.ToDtoExpression)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
