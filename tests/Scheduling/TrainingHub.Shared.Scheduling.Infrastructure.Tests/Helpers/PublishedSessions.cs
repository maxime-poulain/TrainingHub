using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

/// <summary>
/// Published sessions with one on-site occurrence, and the enrollments members take in them, built
/// through the domain the way a use case builds them.
/// </summary>
public static class PublishedSessions
{
    /// <summary>Two groups with overlapping dates, led by different trainers. The first may meet every week.</summary>
    public static async Task<(Guid Source, Guid Destination)> TransferSessionsAsync(SchedulingStore store, bool weekly = false)
    {
        ArgumentNullException.ThrowIfNull(store);
        var source = weekly ? Sessions.PublishedWeekly() : Sessions.Published();
        var destination = Sessions.ReadyDraft(Deliveries.Remote(), source.Session.TrainingId);
        destination.Session.PublishOnOffer(destination.Calendar, Moments.Now).ShouldBeSuccess();

        await using var context = store.OpenSession();
        foreach (var group in new[] { source, destination })
        {
            new TrainerCalendarRepository(context).Add(group.Calendar);
            new TrainingSessionRepository(context).Add(group.Session);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return (source.Session.Id.Value, destination.Session.Id.Value);
    }

    /// <summary>A published session whose only occurrence starts in the given number of days.</summary>
    /// <param name="calendar">The calendar of the trainer who delivers it.</param>
    /// <param name="days">How many days from now its occurrence starts.</param>
    /// <returns>The session, published on offer.</returns>
    public static TrainingSession Planned(TrainerCalendar calendar, int days)
    {
        var session = TrainingSession.CreateDraft(TrainingSessionId.Generate(), TrainingId.Generate(), calendar.Id, null);
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();

        return session;
    }

    /// <summary>Two sessions with only fifteen minutes to reach Charleroi.</summary>
    public static async Task<(Guid Morning, Guid Afternoon)> ShortTripAsync(SchedulingStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var morning = Sessions.Published();
        var afternoon = Sessions.InCharleroi();
        await using var context = store.OpenSession();
        foreach (var (session, calendar) in new[] { morning, afternoon })
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return (morning.Session.Id.Value, afternoon.Session.Id.Value);
    }

    /// <summary>A member enrolled in the room of a hybrid session of five weekly classes.</summary>
    public static async Task<(Guid Session, Guid Enrollment, TrainerId Trainer)> WeeklyAsync(SchedulingStore store, UserId member)
    {
        ArgumentNullException.ThrowIfNull(store);
        var (session, calendar) = Sessions.PublishedWeekly();
        var enrollment = Enroll(session, member);

        await using var context = store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return (session.Id.Value, enrollment.Id.Value, session.TrainerId);
    }

    /// <summary>Stores an enrollment canceled with its session before the first start.</summary>
    public static async Task<Guid> CanceledEnrollmentAsync(SchedulingStore store, UserId member)
    {
        ArgumentNullException.ThrowIfNull(store);
        var (session, calendar) = Sessions.Published();
        var enrollment = Enroll(session, member);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();
        EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();

        await using var context = store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return enrollment.Id.Value;
    }

    /// <summary>One taught occurrence and another lost to cancellation or explicitly not given.</summary>
    public static async Task<Guid> PartlyDeliveredEnrollmentAsync(SchedulingStore store, UserId member, bool canceled)
    {
        ArgumentNullException.ThrowIfNull(store);
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = Enroll(session, member);
        var days = session.Occurrences.OrderBy(day => day.FirstStart).ToArray();
        var first = AttendanceSheet.Open(session, days[0].Id, [enrollment], days[0].FirstStart).ShouldBeSuccess();
        first.Close(days[0].Schedule.EndsAt).ShouldBeSuccess();
        await using var context = store.OpenSession();
        var sheets = new AttendanceSheetRepository(context);
        sheets.Add(first);
        if (canceled)
        {
            TrainingSessionPlanningDomainService.Cancel(
                session, calendar, Cancellations.ByTheTrainer(days[0].Schedule.EndsAt)).ShouldBeSuccess();
            EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();
        }
        else
        {
            var second = AttendanceSheet.Open(session, days[1].Id, [enrollment], days[1].FirstStart).ShouldBeSuccess();
            second.DeclareNotGiven(NotGivenCause.Other, null, days[1].Schedule.EndsAt).ShouldBeSuccess();
            sheets.Add(second);
            session.Complete([days[0].Id, days[1].Id]).ShouldBeSuccess();
        }

        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return enrollment.Id.Value;
    }

    /// <summary>
    /// A completed session with its open survey: one class given, attended by some participants and missed by one more.
    /// </summary>
    /// <param name="store">The store that receives them.</param>
    /// <param name="trainer">The trainer who delivered it.</param>
    /// <param name="present">How many participants were present.</param>
    /// <param name="completedAt">When the session became completed.</param>
    /// <returns>What was stored.</returns>
    public static async Task<SurveyedSession> SurveyedAsync(
        SchedulingStore store, TrainerId trainer, int present, DateTimeOffset completedAt)
    {
        ArgumentNullException.ThrowIfNull(store);
        var session = Planned(TrainerCalendar.OpenFor(trainer), days: 30);
        var enrollments = Enumerable.Range(0, present + 1).Select(_ => Enroll(session, UserId.Generate())).ToArray();
        var sheet = Surveys.GivenClass(session, 0, AttendanceMark.Present, enrollments);
        MarkAbsent(sheet, enrollments[^1], completedAt);
        return await StoreSurveyedAsync(store, session, [sheet], enrollments, completedAt);
    }

    /// <summary>
    /// The same over three weekly classes, where two participants were on break for the second one and missed the third.
    /// One of them was present at the first class, and the other attended none.
    /// </summary>
    /// <param name="store">The store that receives them.</param>
    /// <param name="completedAt">When the session became completed.</param>
    /// <returns>What was stored.</returns>
    public static async Task<SurveyedSession> SurveyedAfterABreakAsync(SchedulingStore store, DateTimeOffset completedAt)
    {
        ArgumentNullException.ThrowIfNull(store);
        var session = Sessions.PublishedWeekly(3).Session;
        var enrollments = new[] { Enroll(session, UserId.Generate()), Enroll(session, UserId.Generate()) };
        foreach (var enrollment in enrollments)
        {
            Surveys.TakeBreak(session, enrollment, 1);
        }

        var first = Surveys.GivenClass(session, 0, AttendanceMark.Present, enrollments);
        MarkAbsent(first, enrollments[^1], completedAt);
        AttendanceSheet[] sheets =
        [
            first,
            Surveys.GivenClass(session, 1, AttendanceMark.Present, enrollments),
            Surveys.GivenClass(session, 2, AttendanceMark.Absent, enrollments)
        ];
        return await StoreSurveyedAsync(store, session, sheets, enrollments, completedAt);
    }

    private static void MarkAbsent(AttendanceSheet sheet, Enrollment enrollment, DateTimeOffset now)
        => sheet.CorrectMarkByAdministrator(enrollment.Id, AttendanceMark.Present, AttendanceMark.Absent,
            AttendanceCorrectionReason.Create("Signed register").ShouldBeSuccess(), UserId.Generate(), now).ShouldBeSuccess();

    // The last enrollment is the one that attended nothing.
    private static async Task<SurveyedSession> StoreSurveyedAsync(SchedulingStore store, TrainingSession session,
        IEnumerable<AttendanceSheet> sheets, Enrollment[] enrollments, DateTimeOffset completedAt)
    {
        Surveys.Complete(session);

        await using var context = store.OpenSession();
        new TrainingSessionRepository(context).Add(session);
        foreach (var sheet in sheets)
        {
            new AttendanceSheetRepository(context).Add(sheet);
        }

        new FeedbackSurveyRepository(context).Add(FeedbackSurvey.Open(session, completedAt).ShouldBeSuccess());
        foreach (var enrollment in enrollments)
        {
            new EnrollmentRepository(context).Add(enrollment);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return new SurveyedSession(session, enrollments[..^1], enrollments[^1]);
    }

    /// <summary>
    /// Postpones one occurrence of a stored session without a new date, as its trainer does, and
    /// frees the trainer's calendar of the slot (ADR 0183).
    /// </summary>
    /// <param name="store">The store that holds the session and its trainer's calendar.</param>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="occurrenceId">The occurrence that loses its date.</param>
    /// <param name="now">The instant the postponement is recorded.</param>
    /// <returns>A task that completes once the postponement is stored.</returns>
    public static async Task PostponeWithoutDateAsync(
        SchedulingStore store, Guid trainingSessionId, Guid occurrenceId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(store);
        await using var context = store.OpenSession();
        var session = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(trainingSessionId)))!;
        var calendar = (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(session.TrainerId))!;
        TrainingSessionPlanningDomainService
            .PostponeWithoutDate(session, calendar, TrainingOccurrenceId.Create(occurrenceId), now)
            .ShouldBeSuccess();
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    /// <summary>
    /// Takes the training of a stored session off the offer, so that the session is kept for the
    /// participants it has and takes nobody else (ADR 0118).
    /// </summary>
    /// <param name="store">The store that holds the session and its trainer's calendar.</param>
    /// <param name="trainingSessionId">A session with at least one participant.</param>
    /// <param name="now">The instant the training leaves the offer.</param>
    /// <returns>A task that completes once the session is stored kept.</returns>
    public static async Task KeepForItsParticipantsAsync(SchedulingStore store, Guid trainingSessionId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(store);
        await using var context = store.OpenSession();
        var session = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(trainingSessionId)))!;
        var calendar = (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(session.TrainerId))!;
        TrainingSessionPlanningDomainService
            .WithdrawTraining(session, calendar, TrainingWithdrawal.Reversible, now)
            .ShouldBeSuccess();
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    /// <summary>An on-site seat taken in a session by a verified member.</summary>
    /// <param name="session">The session.</param>
    /// <param name="participant">The member.</param>
    /// <returns>The confirmed enrollment.</returns>
    public static Enrollment Enroll(TrainingSession session, UserId participant)
        => EnrollmentDomainService.EnrollAsync(
                session,
                EnrollmentId.Generate(),
                participant,
                null,
                DeliveryChoice.Onsite,
                new ParticipantVerifications(),
                new EnrollmentQuestions(),
                Moments.Now)
            .GetAwaiter().GetResult()
            .ShouldBeSuccess();
}

/// <summary>A completed session whose survey is open, and who may answer it.</summary>
/// <param name="Session">The session.</param>
/// <param name="Present">The enrollments present at its class.</param>
/// <param name="Absent">The enrollment that missed it.</param>
public sealed record SurveyedSession(TrainingSession Session, IReadOnlyList<Enrollment> Present, Enrollment Absent);
