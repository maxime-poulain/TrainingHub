using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.GetByCurrentTrainer;
using TrainingHub.Shared;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainerCalendars;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainerCalendars.GetByCurrentTrainer;

/// <summary>Projects the two documents and their shared version only for the caller.</summary>
public sealed class GetTrainerCalendarByCurrentTrainerQueryHandler(
    SchedulingDbContext schedulingDbContext,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider)
    : IQueryHandler<GetTrainerCalendarByCurrentTrainerQuery, TrainerCalendarDto>
{
    /// <inheritdoc />
    public async ValueTask<TrainerCalendarDto> Handle(
        GetTrainerCalendarByCurrentTrainerQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trainerId = TrainerId.Create(currentUserService.TrainerId);
        var now = timeProvider.GetUtcNow();
        return await schedulingDbContext.TrainerCalendars
            .AsNoTracking()
            .Where(calendar => calendar.Id == trainerId)
            .Select(calendar => TrainerCalendarProjections.From(
                EF.Property<List<Unavailability>>(calendar, TrainerCalendarConfiguration.UnavailabilitiesField),
                EF.Property<List<CalendarCommitment>>(calendar, TrainerCalendarConfiguration.CommitmentsField),
                calendar.RowVersion,
                now))
            .FirstOrDefaultAsync(cancellationToken) ?? TrainerCalendarProjections.Empty;
    }
}
