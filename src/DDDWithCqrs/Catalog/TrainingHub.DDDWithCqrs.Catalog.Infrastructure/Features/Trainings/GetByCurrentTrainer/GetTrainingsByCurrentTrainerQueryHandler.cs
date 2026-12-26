using System.Linq.Expressions;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.GetByCurrentTrainer;
using TrainingHub.Shared;
using TrainingHub.Shared.Catalog.Application.Dtos.Training;
using TrainingHub.Shared.Catalog.Application.Projections;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Catalog.Infrastructure.Repositories;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.DDDWithCqrs.Catalog.Infrastructure.Features.Trainings.GetByCurrentTrainer;

/// <summary>
/// Projects the calling trainer's trainings, filtered in the database rather than after it.
/// </summary>
/// <remarks>
/// The trainer is resolved here rather than received, which is what makes the query safe by
/// construction: no call site can name a different one, because there is no parameter to name it
/// with. <c>CreateTrainingCommandHandler</c> resolves the owner of a new training the same way.
/// <para>
/// The <c>Where</c> is composed before <c>ToPagedResultAsync</c>, so the filter reaches SQL and the
/// count and the page agree on the same set. Filtering a materialized page instead would page over
/// everybody's trainings and then remove most of them — a caller would receive a short page, a
/// wrong total, and rows that were read before being discarded.
/// </para>
/// <para>
/// The training changed last comes first, by the one order the layered host's repository calls too
/// (ADR 0226).
/// </para>
/// </remarks>
public sealed class GetTrainingsByCurrentTrainerQueryHandler(
    TrainingContext trainingContext,
    ICurrentUserService currentUserService)
    : IQueryHandler<GetTrainingsByCurrentTrainerQuery, PagedResult<TrainingDto>>
{
    // The shared projection, reading the topics from the column the model maps them to (ADR 0107).
    private static readonly Expression<Func<Training, TrainingDto>> ToDto =
        StoredTopics.ReadFromTheirColumn(TrainingProjections.ToDtoExpression);

    /// <summary>
    /// Runs the command.
    /// </summary>
    public async ValueTask<PagedResult<TrainingDto>> Handle(
        GetTrainingsByCurrentTrainerQuery request,
        CancellationToken cancellationToken)
    {
        var trainerId = TrainerId.Create(currentUserService.TrainerId);

        return await trainingContext.Trainings
            .Where(training => training.TrainerId == trainerId)
            .LastChangedFirst()
            .ToPagedResultAsync(ToDto, request.Paging, cancellationToken);
    }
}
