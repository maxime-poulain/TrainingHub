using Moq;
using TrainingHub.DDD.Scheduling.Application.Services.TrainerReplacementServices;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.TrainerReplacementServices;

/// <summary>Run the consent and assignment window scenario through the classic service.</summary>
public sealed class TrainerReplacementApplicationServiceTests : TrainerReplacementChangeTests
{
    /// <inheritdoc />
    protected override Task<Result> TakeBackAsync(SchedulingDbContext context, OwnClassRequest request, bool administration)
        => Service(context).TakeBackAbsenceAsync(request, administration, CancellationToken.None);

    /// <inheritdoc />
    protected override Task<Result> RequestReturnAsync(SchedulingDbContext context, OwnClassRequest request)
        => Service(context).RequestReturnAsync(request, CancellationToken.None);

    /// <inheritdoc />
    protected override Task<Result> GiveUpAsync(SchedulingDbContext context, OwnClassRequest request)
        => Service(context).GiveUpAsync(request, CancellationToken.None);

    /// <inheritdoc />
    protected override Task<Result> PostponeAsync(SchedulingDbContext context, PostponeOccurrenceRequest request, bool administration)
        => Service(context).PostponeAsync(request, administration, CancellationToken.None);

    /// <inheritdoc />
    protected override Task<Result> CancelAsync(SchedulingDbContext context, CancelOccurrenceRequest request, bool administration)
        => Service(context).CancelOccurrenceAsync(request, administration, CancellationToken.None);

    /// <inheritdoc />
    protected override Task<Result> MoveAsync(SchedulingDbContext context, ChangeOccurrenceVenueRequest request, bool administration)
        => Service(context).ChangeOccurrenceVenueAsync(request, administration, CancellationToken.None);

    /// <inheritdoc />
    protected override Task<Result> ProposeAsync(SchedulingDbContext context, ReplacementProposalRequest request, bool administration)
        => Service(context).ProposeAsync(request, administration, CancellationToken.None);

    /// <inheritdoc />
    protected override Task<Result> AcceptAsync(SchedulingDbContext context, Guid sessionId, Guid invitationId)
        => Service(context).AnswerAsync(sessionId, invitationId, true, CancellationToken.None);

    /// <inheritdoc />
    protected override Task<PagedResult<ReplacementSessionDto>> ReadAsync(SchedulingDbContext context, bool administration)
        => Service(context).GetAsync(administration, new PageRequest(), CancellationToken.None);

    private TrainerReplacementApplicationService Service(SchedulingDbContext context) => new(
        Change(context), Cancellation(context), Venue(context), Read(context), new TrainingSessionRepository(context),
        new EnrollmentRepository(context), Mock.Of<ICurrentUserService>(), new RosterAccounts(), TimeProvider.System);
}
