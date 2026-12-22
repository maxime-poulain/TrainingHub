using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.GetAccommodations;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Accommodations;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainerReplacements.GetAccommodations;

/// <summary>Read only the requests for classes the caller organizes or teaches (ADR 0202).</summary>
public sealed class GetAccommodationRequestsBySessionQueryHandler(
    SchedulingDbContext context, ICurrentUserService caller, IAccountNameStore accounts, TimeProvider clock)
    : IQueryHandler<GetAccommodationRequestsBySessionQuery, PagedResult<AccommodationRequestDto>?>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<AccommodationRequestDto>?> Handle(
        GetAccommodationRequestsBySessionQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sessionId = TrainingSessionId.Create(request.TrainingSessionId);
        var trainer = request.Administration ? null : TrainerId.Create(caller.TrainerId);
        var session = await context.TrainingSessions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken);
        if (session is null || !AccommodationProjections.MayRead(session, trainer))
        {
            return null;
        }

        var enrollments = await context.Enrollments.AsNoTracking()
            .Where(item => item.TrainingSessionId == sessionId && item.Status == EnrollmentStatus.Confirmed
                && item.AccommodationRequest != null)
            .ToListAsync(cancellationToken);
        return await AccommodationProjections.RequestsAsync(
            session, enrollments, trainer, accounts, clock.GetUtcNow(), request.Paging, cancellationToken);
    }
}
