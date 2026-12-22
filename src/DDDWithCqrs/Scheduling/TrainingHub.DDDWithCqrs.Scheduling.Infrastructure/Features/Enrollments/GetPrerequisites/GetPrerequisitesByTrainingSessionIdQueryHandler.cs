using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetPrerequisites;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetPrerequisites;

/// <summary>
/// Reads which training the session delivers, then asks the Catalog what that training requires.
/// </summary>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="trainingPrerequisites">The Catalog's answer, through the port no context owns (ADR 0116).</param>
public sealed class GetPrerequisitesByTrainingSessionIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    ITrainingPrerequisitesQuery trainingPrerequisites)
    : IQueryHandler<GetPrerequisitesByTrainingSessionIdQuery, SessionPrerequisitesDto?>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// What to confirm, or <see langword="null"/> when no such session is published or it is kept for
    /// its participants.
    /// </returns>
    public async ValueTask<SessionPrerequisitesDto?> Handle(
        GetPrerequisitesByTrainingSessionIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var sessionId = TrainingSessionId.Create(request.TrainingSessionId);
        var trainingId = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => session.Id == sessionId
                && session.Status == TrainingSessionStatus.Published
                && !session.KeptForItsParticipants)
            .Select(session => session.TrainingId)
            .FirstOrDefaultAsync(cancellationToken);

        if (trainingId is null)
        {
            return null;
        }

        var prerequisites = await StatedPrerequisitesFactory.FromTheTrainingAsync(
            trainingPrerequisites, trainingId.Value, cancellationToken);

        return prerequisites.ToDto();
    }
}
