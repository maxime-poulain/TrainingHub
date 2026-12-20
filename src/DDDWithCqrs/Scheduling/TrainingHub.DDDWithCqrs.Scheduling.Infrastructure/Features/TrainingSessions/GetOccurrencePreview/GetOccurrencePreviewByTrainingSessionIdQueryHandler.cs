using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetOccurrencePreview;
using TrainingHub.Shared;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainingSessions.GetOccurrencePreview;

/// <summary>Reads only ownership and the calendar's commitments document. Preview reserves nothing.</summary>
public sealed class GetOccurrencePreviewByTrainingSessionIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    ICurrentUserService currentUserService)
    : IQueryHandler<GetOccurrencePreviewByTrainingSessionIdQuery, OccurrencePreviewDto?>
{
    /// <inheritdoc />
    public async ValueTask<OccurrencePreviewDto?> Handle(
        GetOccurrencePreviewByTrainingSessionIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var sessionId = TrainingSessionId.Create(request.TrainingSessionId);
        var trainerId = TrainerId.Create(currentUserService.TrainerId);
        var ownSession = await schedulingDbContext.TrainingSessions.AsNoTracking()
            .Where(session => session.Id == sessionId && session.TrainerId == trainerId)
            .Select(session => new { session.Delivery })
            .SingleOrDefaultAsync(cancellationToken);
        if (ownSession is null)
        {
            return null;
        }

        var availability = await schedulingDbContext.TrainerCalendars.AsNoTracking()
            .Where(calendar => calendar.Id == trainerId)
            .Select(calendar => new
            {
                Commitments = EF.Property<List<CalendarCommitment>>(calendar, TrainerCalendarConfiguration.CommitmentsField),
                Periods = EF.Property<List<Unavailability>>(calendar, TrainerCalendarConfiguration.UnavailabilitiesField)
            })
            .SingleOrDefaultAsync(cancellationToken);
        return request.Preview.Preview(availability?.Commitments ?? [], availability?.Periods ?? [],
            ownSession.Delivery?.Location?.Address);
    }
}
