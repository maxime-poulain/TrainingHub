using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Answer;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.ChangeVenue;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Get;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.GiveUp;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Postpone;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Propose;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.RequestReturn;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.TakeBack;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainerReplacements.Get;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Features.TrainerReplacements;

/// <summary>Run the consent and assignment window scenario through both commands and the read handler.</summary>
public sealed class TrainerReplacementHandlerTests : TrainerReplacementChangeTests
{
    /// <inheritdoc />
    protected override Task<Result> TakeBackAsync(SchedulingDbContext context, OwnClassRequest request, bool administration)
        => new TakeBackAbsenceCommandHandler(Change(context))
            .Handle(new TakeBackAbsenceCommand(request, administration), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<Result> RequestReturnAsync(SchedulingDbContext context, OwnClassRequest request)
        => new RequestClassReturnCommandHandler(Change(context))
            .Handle(new RequestClassReturnCommand(request), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<Result> GiveUpAsync(SchedulingDbContext context, OwnClassRequest request)
        => new GiveUpClassCommandHandler(Change(context))
            .Handle(new GiveUpClassCommand(request), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<Result> PostponeAsync(SchedulingDbContext context, PostponeOccurrenceRequest request, bool administration)
        => new PostponeOccurrenceCommandHandler(Change(context))
            .Handle(new PostponeOccurrenceCommand(request, administration), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<Result> CancelAsync(SchedulingDbContext context, CancelOccurrenceRequest request, bool administration)
        => new CancelOccurrenceCommandHandler(Cancellation(context))
            .Handle(new CancelOccurrenceCommand(request, administration), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<Result> MoveAsync(SchedulingDbContext context, ChangeOccurrenceVenueRequest request, bool administration)
        => new ChangeOccurrenceVenueCommandHandler(Venue(context))
            .Handle(new ChangeOccurrenceVenueCommand(request, administration), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<Result> ProposeAsync(SchedulingDbContext context, ReplacementProposalRequest request, bool administration)
        => new ProposeTrainerReplacementCommandHandler(Change(context))
            .Handle(new ProposeTrainerReplacementCommand(request, administration), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<Result> AcceptAsync(SchedulingDbContext context, Guid sessionId, Guid invitationId)
        => new AnswerTrainerReplacementCommandHandler(Change(context))
            .Handle(new AnswerTrainerReplacementCommand(sessionId, invitationId, true), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<PagedResult<ReplacementSessionDto>> ReadAsync(SchedulingDbContext context, bool administration)
        => new GetReplacementSessionsByScopeQueryHandler(Read(context))
            .Handle(new GetReplacementSessionsByScopeQuery(administration, new PageRequest()), CancellationToken.None).AsTask();
}
