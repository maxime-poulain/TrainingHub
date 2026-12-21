using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>
/// What a member on a waiting list reads of the days their request covers, through the real model.
/// </summary>
public sealed class WaitingEntryQueryTests
{
    /// <summary>
    /// A request covers every day of its session and names the one postponed without a new date as
    /// a former slot, so that the waiting list and the invitation word it as one (ENR-55, #310).
    /// </summary>
    [Fact]
    public async Task ADayAwaitingANewDate_IsReadAsAFormerSlot_BesideTheDayThatKeepsItsDate()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, calendar) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 1));
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        var member = UserId.Generate();
        (await EnrollmentDomainService.JoinWaitingListAsync(
            session, member, null, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, days[0].Id, Moments.Now).ShouldBeSuccess();
        await using (var seed = store.OpenSession())
        {
            seed.TrainerCalendars.Add(calendar);
            seed.TrainingSessions.Add(session);
            await seed.SaveChangesAsync();
        }

        await using var context = store.OpenSession();
        var entry = await new WaitingEntryQuery(context).GetAsync(session.Id.Value, member.Value, Moments.Now);

        entry.Should().NotBeNull();
        entry.Occurrences.Select(day => (day.StartsAt, day.Postponed)).Should().Equal(
            (days[0].Schedule.StartsAt, true), (days[1].Schedule.StartsAt, false));
    }
}
