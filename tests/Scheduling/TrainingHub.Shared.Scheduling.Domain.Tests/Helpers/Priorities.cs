using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// The two sessions a waiting priority goes between: one that was full, and the next one of the same training
/// (WAI-12 to WAI-14).
/// </summary>
public static class Priorities
{
    /// <summary>When the next session opens to everybody: Monday 10 May 2027 at 10:00 in Brussels.</summary>
    public static readonly DateTimeOffset Opening = new(2027, 5, 10, 8, 0, 0, TimeSpan.Zero);

    /// <summary>When its seats are first offered to the members who waited, ten days before.</summary>
    public static readonly DateTimeOffset Start = Opening.AddDays(-10);

    /// <summary>A session with two seats, both taken, whose first class is thirty days away, and the members waiting for it.</summary>
    /// <param name="training">The training.</param>
    /// <param name="members">The members, in the order of their requests, one minute apart.</param>
    /// <returns>The session.</returns>
    public static Task<PlannedSession> WaitedForAsync(TrainingId training, params UserId[] members)
        => WaitedForAsync(training, Deliveries.Onsite(2), members);

    /// <summary>The same with a delivery of the test's own, which keeps two seats in the room.</summary>
    /// <param name="training">The training.</param>
    /// <param name="delivery">Where the session is given.</param>
    /// <param name="members">The members, in the order of their requests, one minute apart.</param>
    /// <returns>The session.</returns>
    public static async Task<PlannedSession> WaitedForAsync(TrainingId training, DeliveryConfiguration delivery, params UserId[] members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var planned = Full(training, Moments.ScheduleIn(30).StartsAt, delivery);
        for (var index = 0; index < members.Length; index++)
        {
            await JoinAsync(planned, members[index], Moments.Now.AddMinutes(index));
        }

        return planned;
    }

    /// <summary>A session on offer since last week, whose two seats are taken.</summary>
    /// <param name="training">The training.</param>
    /// <param name="start">Its first class.</param>
    /// <param name="delivery">Where it is given, two seats on site by default.</param>
    /// <param name="closes">When its enrollment closes, the day before its first class by default.</param>
    /// <returns>The session.</returns>
    public static PlannedSession Full(TrainingId training, DateTimeOffset start, DeliveryConfiguration? delivery = null,
        DateTimeOffset? closes = null)
    {
        var planned = Planned(training, Moments.Now.AddDays(-7), start, delivery ?? Deliveries.Onsite(2), Moments.Now, minimum: 2, closes);
        planned.Session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        planned.Session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        return planned;
    }

    /// <summary>The next session of the training, whose only class is five weeks after its opening.</summary>
    /// <param name="training">The training.</param>
    /// <param name="seats">The seats of its room.</param>
    /// <param name="opening">When it opens to everybody, <see cref="Opening"/> by default.</param>
    /// <param name="published">When it is published, <see cref="Moments.Now"/> by default.</param>
    /// <param name="delivery">Where it is given, on site by default.</param>
    /// <returns>The session.</returns>
    public static PlannedSession Next(TrainingId training, int seats = 10, DateTimeOffset? opening = null,
        DateTimeOffset? published = null, DeliveryConfiguration? delivery = null)
    {
        var opensAt = opening ?? Opening;
        return Planned(training, opensAt, opensAt.AddDays(35), delivery ?? Deliveries.Onsite(seats), published ?? Moments.Now, minimum: 1);
    }

    /// <summary>Asks for a seat in a full session.</summary>
    /// <param name="session">The session.</param>
    /// <param name="member">The member.</param>
    /// <param name="now">When they ask.</param>
    /// <returns>A task that completes once they wait.</returns>
    public static async Task JoinAsync(PlannedSession session, UserId member, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        (await EnrollmentDomainService.JoinWaitingListAsync(session.Session, member, null,
            new ParticipantVerifications(), new EnrollmentQuestions(), now)).ShouldBeSuccess();
    }

    /// <summary>Offers the free seats of a session to the members who waited for the others, all of whom may enroll.</summary>
    /// <param name="session">The session that opens soon.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="others">The other sessions of the training.</param>
    /// <returns>The members served by this call, in order.</returns>
    public static async Task<IReadOnlyCollection<UserId>> ServeAsync(
        PlannedSession session, DateTimeOffset now, params PlannedSession[] others)
    {
        ArgumentNullException.ThrowIfNull(session);
        var before = session.Session.DomainEvents.Count;
        (await EnrollmentDomainService.OfferPrioritySeatsAsync(session.Session, [.. others.Select(other => other.Session)],
            new ParticipantVerifications(), new EnrollmentQuestions(), (_, _) => Task.FromResult<TrainerId?>(null), now)).ShouldBeSuccess();
        return [.. session.Session.DomainEvents.Skip(before).OfType<SeatOfferedDomainEvent>().Select(offer => offer.Member)];
    }

    private static PlannedSession Planned(TrainingId training, DateTimeOffset opensAt, DateTimeOffset start,
        DeliveryConfiguration delivery, DateTimeOffset published, int minimum, DateTimeOffset? closes = null)
    {
        var planned = Sessions.ReadyDraft(Deliveries.Hybrid(), training, OccurrenceSchedule.Create(start, start.AddHours(3)).ShouldBeSuccess());
        planned.Session.ChangeMinimumParticipants(MinimumParticipants.Create(minimum).ShouldBeSuccess()).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(planned.Session, planned.Calendar, delivery, Moments.Now).ShouldBeSuccess();
        planned.Session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(opensAt, closes ?? start.AddDays(-1)).ShouldBeSuccess(), Moments.Now).ShouldBeSuccess();
        planned.Session.PublishOnOffer(planned.Calendar, published).ShouldBeSuccess();
        planned.Session.ClearDomainEvents();
        return planned;
    }
}
