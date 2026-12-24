using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>What both notices of a make-up say of it (ADR 0200).</summary>
internal static class MakeUpNoticeReading
{
    public static async Task<MakeUpNotice> ToNoticeAsync(
        this MakeUpChangedIntegrationEvent fact, ITrainingTitleQuery titleQuery, CancellationToken cancellationToken)
        => new(await titleQuery.TitleOfAsync(fact.TrainingId, cancellationToken),
            fact.Step, fact.MissedStart, fact.HostStart, fact.ConfirmBy, fact.ClosesAt, fact.Seat);
}
