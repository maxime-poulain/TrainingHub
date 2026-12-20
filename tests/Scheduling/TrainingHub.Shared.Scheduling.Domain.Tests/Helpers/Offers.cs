using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// The Catalog's answer to whether a training is on offer, as the tests choose it.
/// </summary>
public static class Offers
{
    /// <summary>Answers that every training is on offer.</summary>
    public static ITrainingOffer OnOffer { get; } = new Fixed(isOnOffer: true);

    /// <summary>Answers that no training is on offer.</summary>
    public static ITrainingOffer NotOnOffer { get; } = new Fixed(isOnOffer: false);

    /// <summary>
    /// Publishes a session whose training is on offer, for the tests that are about something
    /// else.
    /// </summary>
    /// <remarks>
    /// <see cref="OnOffer"/> answers at once, so the task has completed by the time it is read: no
    /// thread waits on anything here.
    /// </remarks>
    /// <param name="session">The session to publish.</param>
    /// <param name="calendar">The trainer’s calendar.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>What <see cref="TrainingSessionPlanningDomainService.PublishAsync"/> answered.</returns>
    public static Result PublishOnOffer(this TrainingSession session, TrainerCalendar calendar, DateTimeOffset now)
        => TrainingSessionPlanningDomainService.PublishAsync(session, calendar, OnOffer, now).GetAwaiter().GetResult();

    private sealed class Fixed(bool isOnOffer) : ITrainingOffer
    {
        public Task<bool> IsOnOfferAsync(TrainingId trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(isOnOffer);
    }
}
