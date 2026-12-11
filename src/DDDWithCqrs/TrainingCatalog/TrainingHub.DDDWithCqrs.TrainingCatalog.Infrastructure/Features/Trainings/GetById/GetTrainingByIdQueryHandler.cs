using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.TrainingCatalog.Application.Features.Trainings.GetById;
using TrainingHub.Shared;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.TrainingCatalog.Application.Dtos.Training;
using TrainingHub.Shared.TrainingCatalog.Application.Projections;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.TrainingCatalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.TrainingCatalog.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.DDDWithCqrs.TrainingCatalog.Infrastructure.Features.Trainings.GetById;

/// <summary>
/// Reads one training, and only if it belongs to the caller.
/// </summary>
/// <remarks>
/// The ownership clause is part of the query rather than a check after it: a training belonging to
/// somebody else is not found, so nothing is read before being refused and the answer carries no
/// trace of it. The action turns the null into a 404 — not a 403, which would confirm that the
/// identifier names something real.
/// <para>
/// This endpoint is the one read by identifier that survives. It is what the edit form loads, and
/// what the <c>Location</c> of a creation points at, so it could not go the way of the four
/// catalog reads; scoping it to its owner is what makes keeping it safe.
/// </para>
/// </remarks>
public sealed class GetTrainingByIdQueryHandler(
    TrainingContext trainingContext,
    ICurrentUserService currentUserService)
    : IQueryHandler<GetTrainingByIdQuery, TrainingDto?>
{
    // The shared projection, reading the topics from the column the model maps them to (ADR 0107).
    private static readonly Expression<Func<Training, TrainingDto>> ToDto =
        StoredTopics.ReadFromTheirColumn(TrainingProjections.ToDtoExpression);

    /// <summary>
    /// Runs the command.
    /// </summary>
    public async ValueTask<TrainingDto?> Handle(GetTrainingByIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trainingId = TrainingId.Create(request.Id);
        var trainerId = TrainerId.Create(currentUserService.TrainerId);

        return await trainingContext.Trainings
            .Where(training => training.Id == trainingId && training.TrainerId == trainerId)
            .Select(ToDto)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
