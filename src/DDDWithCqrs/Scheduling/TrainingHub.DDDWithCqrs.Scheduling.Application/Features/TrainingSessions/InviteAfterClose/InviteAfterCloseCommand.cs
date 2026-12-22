using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.InviteAfterClose;

/// <summary>Authorize a single invitation after a successful close.</summary>
public sealed class InviteAfterCloseCommand : ICommand<Result>
{
    /// <summary>The session owned by the caller.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The member's account, absent for the next waiting member.</summary>
    public Guid? MemberId { get; init; }

    /// <summary>Whether to offer remote attendance.</summary>
    public bool Remote { get; init; }
}

/// <summary>Only the principal trainer can authorize this invitation.</summary>
public sealed class InviteAfterCloseCommandHandler(
    ITrainingSessionRepository sessions,
    ICurrentUserService caller,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<InviteAfterCloseCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(InviteAfterCloseCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = timeProvider.GetUtcNow();
        var invitation = new LateInvitationRequest(request.MemberId, request.Remote);
        var invitationResult = await OwnTrainingSessionChange.ActAsync(
            sessions, unitOfWork, TrainerId.Create(caller.TrainerId), request.TrainingSessionId,
            session => invitation.ApplyAsync(session, now), cancellationToken);
        return invitationResult.Match(_ => Result.Success(), Result.Failure);
    }
}
