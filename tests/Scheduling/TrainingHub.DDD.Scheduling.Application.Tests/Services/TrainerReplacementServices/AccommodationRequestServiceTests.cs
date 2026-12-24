using Moq;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDD.Scheduling.Application.Services.TrainerReplacementServices;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.Accommodations;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.TrainerReplacementServices;

/// <summary>Practical needs through the classic services (ADR 0202).</summary>
public sealed class AccommodationRequestServiceTests : AccommodationRequestChangeTests
{
    /// <inheritdoc />
    protected override Task<Result> RequestAsync(
        SchedulingDbContext context, ISchedulingUnitOfWork unitOfWork, Guid enrollmentId, IReadOnlyList<string> needs, bool consent)
        => Enrollments(context, unitOfWork).RequestAccommodationsAsync(enrollmentId, new AccommodationsRequest { Needs = needs, Consent = consent });

    /// <inheritdoc />
    protected override Task<Result> DeleteAsync(SchedulingDbContext context, ISchedulingUnitOfWork unitOfWork, Guid enrollmentId)
        => Enrollments(context, unitOfWork).DeleteAccommodationRequestAsync(enrollmentId);

    /// <inheritdoc />
    protected override Task<PagedResult<AccommodationRequestDto>?> ReadAsync(
        SchedulingDbContext context, Guid sessionId, bool administration)
        => new TrainerReplacementApplicationService(null!, null!, null!, null!, new TrainingSessionRepository(context),
                new EnrollmentRepository(context), Caller, Accounts, Clock)
            .GetAccommodationRequestsAsync(sessionId, administration, new PageRequest(), CancellationToken.None);

    private EnrollmentApplicationService Enrollments(SchedulingDbContext context, ISchedulingUnitOfWork unitOfWork) => new(
        new TrainingSessionRepository(context), new AttendanceSheetRepository(context), Accounts, new EnrollmentRepository(context),
        new MakeUpRepository(context), Mock.Of<IParticipantVerification>(), Caller, Clock, unitOfWork, Mock.Of<ITrainingTitleQuery>(), Mock.Of<ITrainingPrerequisitesQuery>(),
        Mock.Of<ITrainingOfferQuery>(), Mock.Of<ITrainerPublicPageQuery>(), Mock.Of<IExclusionRefundQuery>(),
        Mock.Of<IEnrollmentRefundQuery>(), Mock.Of<IFeedbackInvitationQuery>(),
        Mock.Of<IWaitingEntryQuery>(), Mock.Of<IMakeUpQuery>(), Accounts);
}
