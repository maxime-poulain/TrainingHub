using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>Offer one place to the next waiting member or a particular account.</summary>
public sealed record LateInvitationRequest(Guid? MemberId, bool Remote)
{
    /// <summary>Only the session owner can authorize this offer.</summary>
    public Task<Result> ApplyAsync(TrainingSession session, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Task.FromResult(session.InviteAfterClose(
            MemberId is { } member ? UserId.Create(member) : null,
            Remote ? DeliveryChoice.Remote : DeliveryChoice.Onsite,
            now));
    }
}
