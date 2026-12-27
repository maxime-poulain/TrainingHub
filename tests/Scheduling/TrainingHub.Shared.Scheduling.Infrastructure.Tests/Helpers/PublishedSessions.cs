using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

/// <summary>
/// Published sessions with one on-site occurrence, and the enrollments members take in them, built
/// through the domain the way a use case builds them.
/// </summary>
public static class PublishedSessions
{
    /// <summary>Two groups with overlapping dates, led by different trainers. The first may meet every week.</summary>
    /// <param name="store">The store.</param>
    /// <param name="weekly">Whether the first group meets every week.</param>
    /// <param name="refundEndsFirst">Whether the first group begins soon enough to leave it after its refund deadline.</param>
    /// <returns>Both sessions.</returns>
    public static async Task<(Guid Source, Guid Destination)> TransferSessionsAsync(
        SchedulingStore store, bool weekly = false, bool refundEndsFirst = false)
    {
        ArgumentNullException.ThrowIfNull(store);
        var source = weekly ? Sessions.PublishedWeekly() : refundEndsFirst ? StartingSoon() : Sessions.Published();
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

    /// <summary>
    /// A session a member waited for in vain, called off since, and the next one of the training ten days before it
    /// opens (ADR 0213).
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="member">The member who waited.</param>
    /// <param name="served">Whether a seat is held for them in the next session, which uses up their request.</param>
    /// <returns>The training and both sessions.</returns>
    public static async Task<(Guid Training, Guid Earlier, Guid Next)> WaitingPriorityAsync(SchedulingStore store, UserId member, bool served)
    {
        ArgumentNullException.ThrowIfNull(store);
        var training = TrainingId.Generate();
        var earlier = await Priorities.WaitedForAsync(training, member);
        var next = Priorities.Next(training);
        if (served)
        {
            await Priorities.ServeAsync(next, Priorities.Start, earlier);
        }
        else
        {
            TrainingSessionPlanningDomainService.Cancel(earlier.Session, earlier.Calendar, Cancellations.ByTheTrainer(Moments.Now.AddDays(1)))
                .ShouldBeSuccess();
        }

        await using var context = store.OpenSession();
        foreach (var (session, calendar) in new[] { earlier, next })
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return (training.Value, earlier.Session.Id.Value, next.Session.Id.Value);
    }

    /// <summary>
    /// The full session a member waits for beside the seat held for them in another one, which they let go a minute
    /// before <see cref="AfterTheSilence"/>. No worker has seen it yet (WAI-16).
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="member">The member.</param>
    /// <returns>The full session.</returns>
    public static async Task<Guid> WaitedForBesideASilenceAsync(SchedulingStore store, UserId member)
    {
        ArgumentNullException.ThrowIfNull(store);
        var training = TrainingId.Generate();
        var running = Priorities.Full(training, Priorities.Opening.AddDays(63));
        await Priorities.JoinAsync(running, member, Moments.Now);
        var next = Priorities.Next(training);
        await Priorities.ServeAsync(next, Priorities.Start, running);
        await using var context = store.OpenSession();
        foreach (var (session, calendar) in new[] { running, next })
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return running.Session.Id.Value;
    }

    /// <summary>A minute after the deadline of the first seats offered before <see cref="Priorities.Opening"/>.</summary>
    public static readonly DateTimeOffset AfterTheSilence = Priorities.Start.AddDays(7).AddMinutes(1);

    /// <summary>A published session whose only occurrence starts in the given number of days.</summary>
    /// <param name="calendar">The calendar of the trainer who delivers it.</param>
    /// <param name="days">How many days from now its occurrence starts.</param>
    /// <param name="training">Its training, or one of its own.</param>
    /// <returns>The session, published on offer.</returns>
    public static TrainingSession Planned(TrainerCalendar calendar, int days, TrainingId? training = null)
    {
        var session = TrainingSession.CreateDraft(TrainingSessionId.Generate(), training ?? TrainingId.Generate(), calendar.Id, null);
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

    /// <summary>
    /// A member marked absent from the first of two weekly classes, which was given, and another trainer's
    /// session of the same training six days later (ADR 0200), open to enrollment until the day before.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="member">The absent member.</param>
    /// <param name="onsiteSeats">The seats of the host room.</param>
    /// <param name="laterHostClass">Whether the host session gives another class two weeks later.</param>
    /// <param name="reported">Whether the member reported beforehand that they would miss the class.</param>
    /// <returns>The enrollment, the missed class, and the class of the host session with its trainer.</returns>
    public static async Task<MakeUpScene> MissedClassAsync(SchedulingStore store, UserId member, int onsiteSeats = 10, bool laterHostClass = false,
        bool reported = true)
    {
        ArgumentNullException.ThrowIfNull(store);
        var (session, calendar) = Sessions.PublishedWeekly(2);
        var enrollment = Enroll(session, member);
        var missed = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        if (reported)
        {
            enrollment.ChangeAbsence(session, missed.Id, member, false, Moments.Now).ShouldBeSuccess();
        }

        var sheet = AttendanceSheet.Open(session, missed.Id, [enrollment], missed.Schedule.StartsAt).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, UserId.Generate(), missed.Schedule.StartsAt).ShouldBeSuccess();
        sheet.Close(missed.Schedule.EndsAt).ShouldBeSuccess();
        var host = Sessions.ReadyDraft(Deliveries.Hybrid(onsiteSeats), session.TrainingId, Moments.ScheduleIn(days: 36));
        var hostClass = host.Session.Occurrences.Single();
        if (laterHostClass)
        {
            TrainingSessionPlanningDomainService.PlanOccurrence(
                host.Session, host.Calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 50), Moments.Now).ShouldBeSuccess();
        }

        host.Session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now.AddDays(-7), hostClass.Schedule.StartsAt.AddDays(-1)).ShouldBeSuccess(),
            Moments.Now).ShouldBeSuccess();
        host.Session.PublishOnOffer(host.Calendar, Moments.Now).ShouldBeSuccess();
        host.Session.ClearDomainEvents();
        session.ClearDomainEvents();
        enrollment.ClearDomainEvents();

        await using var context = store.OpenSession();
        foreach (var planned in new[] { new PlannedSession(session, calendar), host })
        {
            new TrainerCalendarRepository(context).Add(planned.Calendar);
            new TrainingSessionRepository(context).Add(planned.Session);
        }

        new EnrollmentRepository(context).Add(enrollment);
        new AttendanceSheetRepository(context).Add(sheet);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return new MakeUpScene(enrollment.Id.Value, session.Id.Value, missed.Id.Value, missed.Schedule, session.TrainingId.Value,
            host.Session.Id.Value, hostClass.Id.Value, hostClass.Schedule, host.Session.TrainerId);
    }

    /// <summary>A session of the same training by yet another trainer, with one class and nobody in it.</summary>
    /// <param name="store">The store.</param>
    /// <param name="scene">The missed class.</param>
    /// <param name="days">How many days after <see cref="Moments.Now"/> its class starts.</param>
    /// <param name="delivery">How it is given, in a room of ten and remotely when omitted. Its minimum is two.</param>
    /// <param name="opensInDays">How many days after <see cref="Moments.Now"/> its enrollment opens, a week before when omitted.</param>
    /// <returns>The missed class, with that session as its host.</returns>
    public static async Task<MakeUpScene> AnotherHostAsync(
        SchedulingStore store, MakeUpScene scene, int days = 50, DeliveryConfiguration? delivery = null, int opensInDays = -7)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scene);
        var (session, calendar) = Sessions.ReadyDraft(delivery ?? Deliveries.Hybrid(), TrainingId.Create(scene.Training), Moments.ScheduleIn(days));
        var day = session.Occurrences.Single();
        session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now.AddDays(opensInDays), day.Schedule.StartsAt.AddDays(-1)).ShouldBeSuccess(), Moments.Now)
            .ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        session.ClearDomainEvents();

        await using var context = store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return scene with { Host = session.Id.Value, HostClass = day.Id.Value, HostSchedule = day.Schedule, HostTrainer = session.TrainerId };
    }

    /// <summary>The member reports and misses the second class of their session as well.</summary>
    /// <param name="store">The store.</param>
    /// <param name="scene">The first class they missed.</param>
    /// <param name="member">The absent member.</param>
    /// <returns>The same scene, with the second class missed.</returns>
    public static async Task<MakeUpScene> MissTheNextClassAsync(SchedulingStore store, MakeUpScene scene, UserId member)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scene);
        await using var context = store.OpenSession();
        var enrollments = new EnrollmentRepository(context);
        var session = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(scene.Session)))!;
        var enrollment = (await enrollments.GetByIdAsync(EnrollmentId.Create(scene.Enrollment)))!;
        var next = session.Occurrences.MaxBy(day => day.Schedule.StartsAt)!;
        enrollment.ChangeAbsence(session, next.Id, member, false, Moments.Now).ShouldBeSuccess();
        enrollments.Update(enrollment);
        var sheet = AttendanceSheet.Open(session, next.Id, [enrollment], next.Schedule.StartsAt).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, UserId.Generate(), next.Schedule.StartsAt).ShouldBeSuccess();
        sheet.Close(next.Schedule.EndsAt).ShouldBeSuccess();
        new AttendanceSheetRepository(context).Add(sheet);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return scene with { Missed = next.Id.Value, MissedSchedule = next.Schedule };
    }

    /// <summary>
    /// The proposal made before places were held (ADR 0211), so that nothing kept its session, which went back to a
    /// draft and was discarded.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="scene">The missed class and the host session, whose class is proposed.</param>
    public static async Task DiscardTheHostOfAnOldProposalAsync(SchedulingStore store, MakeUpScene scene)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scene);
        await store.ExecuteAsync($"UPDATE [MakeUp] SET [Seat] = NULL");
        await store.ExecuteAsync($"UPDATE [TrainingOccurrence] SET [OnsiteSeatsTaken] = 0, [OnsiteGuestSeats] = 0 WHERE [OnsiteGuestSeats] = 1");
        await using var context = store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var host = (await sessions.GetByIdAsync(TrainingSessionId.Create(scene.Host)))!;
        var calendar = (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(scene.HostTrainer))!;
        host.Unpublish(scene.Asked).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.Discard(host, calendar).ShouldBeSuccess();
        sessions.Delete(host);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    /// <summary>
    /// The class of the host session, asked for and proposed the day after the absence, then confirmed onsite.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="scene">The missed class and the host session.</param>
    /// <param name="member">The absent member.</param>
    /// <param name="confirm">Whether the member confirms the proposal, which books the class.</param>
    public static Task BookMakeUpAsync(SchedulingStore store, MakeUpScene scene, UserId member, bool confirm = true)
    {
        ArgumentNullException.ThrowIfNull(scene);
        return AskToMakeUpAsync(store, scene, member, scene.Asked, (scene.HostClass, scene.HostSchedule.StartsAt), confirm);
    }

    /// <summary>
    /// The booked class is given without the member, who asks to make up the same absence again as soon as its sheet closes.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="scene">The missed class and the host session, whose first class is booked.</param>
    /// <param name="member">The absent member.</param>
    /// <param name="marked">Whether the trainer marks them absent, or closes the sheet without a mark.</param>
    /// <param name="bookLater">Whether the later class of the host session is proposed and booked this time.</param>
    /// <returns>The later class of the host session.</returns>
    public static async Task<Guid> MissMakeUpAsync(SchedulingStore store, MakeUpScene scene, UserId member, bool marked = true, bool bookLater = false)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scene);
        TrainingOccurrence later;
        await using (var context = store.OpenSession())
        {
            var host = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(scene.Host)))!;
            later = host.Occurrences.MaxBy(day => day.Schedule.StartsAt)!;
            var sheet = AttendanceSheet.Open(host, TrainingOccurrenceId.Create(scene.HostClass), [], scene.HostSchedule.StartsAt,
                [context.MakeUps.Single()]).ShouldBeSuccess();
            if (marked)
            {
                sheet.RecordMark(EnrollmentId.Create(scene.Enrollment), AttendanceMark.Absent, UserId.Generate(), scene.HostSchedule.StartsAt)
                    .ShouldBeSuccess();
            }

            sheet.Close(scene.HostSchedule.EndsAt).ShouldBeSuccess();
            new AttendanceSheetRepository(context).Add(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await AskToMakeUpAsync(store, scene, member, scene.HostSchedule.EndsAt, bookLater ? (later.Id.Value, later.Schedule.StartsAt) : null);
        return later.Id.Value;
    }

    /// <summary>
    /// The class of the host session, proposed the day after the absence, and what becomes of it before it begins.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="scene">The missed class and the host session.</param>
    /// <param name="member">The absent member.</param>
    /// <param name="step">Proposed alone, booked, or lost since: moved, given up or canceled. Only a booking holds the class.</param>
    public static async Task TakeMakeUpToAsync(SchedulingStore store, MakeUpScene scene, UserId member, string step)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(step);
        await BookMakeUpAsync(store, scene, member, confirm: !step.StartsWith("Proposed", StringComparison.Ordinal));
        await using var context = store.OpenSession();
        var makeUp = context.MakeUps.Single();
        var host = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(scene.Host)))!;
        var calendar = (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(scene.HostTrainer))!;
        var hostClass = TrainingOccurrenceId.Create(scene.HostClass);
        var later = OccurrenceSchedule.Create(scene.HostSchedule.StartsAt.AddDays(7), scene.HostSchedule.EndsAt.AddDays(7)).ShouldBeSuccess();
        (step switch
        {
            "Proposed" or "Booked" => Result.Success(),
            "Moved" => TrainingSessionPlanningDomainService.RescheduleOccurrence(
                    host, calendar, hostClass, later, RescheduleReason.Planned, UserId.Generate(), scene.Asked)
                .Bind(() => EnrollmentDomainService.MoveMakeUp(host, makeUp, scene.Asked)),
            "GivenUp" => EnrollmentDomainService.CancelMakeUp(host, makeUp, scene.Asked),
            "Canceled" or "ProposedThenCanceled" => TrainingSessionPlanningDomainService.CancelOccurrence(
                    host, calendar, hostClass, Cancellations.ByTheTrainer(scene.Asked), [])
                .Bind(() => EnrollmentDomainService.ReopenMakeUp(host, makeUp, scene.Asked)),
            _ => throw new ArgumentOutOfRangeException(nameof(step), step, "No such step.")
        }).ShouldBeSuccess();
        await context.SaveChangesAsync();
    }

    private static async Task AskToMakeUpAsync(SchedulingStore store, MakeUpScene scene, UserId member, DateTimeOffset now,
        (Guid Id, DateTimeOffset StartsAt)? hostClass, bool confirm = true)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(member);
        var caller = new Mock<ICurrentUserService>();
        caller.SetupGet(user => user.UserId).Returns(member.Value);
        caller.SetupGet(user => user.TrainerId).Returns(scene.HostTrainer.Value);
        await using var context = store.OpenSession();
        var change = new MakeUpChange(new MakeUpRepository(context), new EnrollmentRepository(context), new TrainingSessionRepository(context),
            new AttendanceSheetRepository(context), caller.Object, new SchedulingUnitOfWork(context), new ManualClock(now));
        var id = Guid.NewGuid();
        (await change.RequestAsync(MakeUpId.Create(id), new MakeUpRequest(scene.Enrollment, scene.Missed, null), default)).ShouldBeSuccess();
        if (hostClass is not var (occurrence, startsAt))
        {
            return;
        }

        (await change.ProposeAsync(id, new MakeUpClassRequest(scene.Host, occurrence), default)).ShouldBeSuccess();
        if (confirm)
        {
            (await change.ConfirmAsync(id, new MakeUpConfirmationRequest(startsAt, "Onsite", null), default)).ShouldBeSuccess();
        }
    }

    /// <summary>What may happen around a make-up class once it has been given, none of which takes it back.</summary>
    /// <param name="store">The store.</param>
    /// <param name="scene">The missed class and the host session, whose first class is booked.</param>
    /// <param name="change">The host session completed or canceled, or the participant's own enrollment ended by them or with its session.</param>
    public static async Task ChangeAfterMakeUpAsync(SchedulingStore store, MakeUpScene scene, string change)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scene);
        await using var context = store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var calendars = new TrainerCalendarRepository(context);
        var at = scene.HostSchedule.EndsAt;
        var host = (await sessions.GetByIdAsync(TrainingSessionId.Create(scene.Host)))!;
        var own = (await sessions.GetByIdAsync(TrainingSessionId.Create(scene.Session)))!;
        var enrollment = (await new EnrollmentRepository(context).GetByIdAsync(EnrollmentId.Create(scene.Enrollment)))!;
        switch (change)
        {
            case "HostCompleted":
                Surveys.Complete(host);
                break;
            case "HostCanceled":
                TrainingSessionPlanningDomainService.Cancel(
                    host, (await calendars.GetByTrainerIdAsync(host.TrainerId))!, Cancellations.ByTheTrainer(at)).ShouldBeSuccess();
                break;
            case "Left":
                EnrollmentDomainService.Leave(own, enrollment, at).ShouldBeSuccess();
                break;
            case "OwnSessionCanceled":
                TrainingSessionPlanningDomainService.Cancel(
                    own, (await calendars.GetByTrainerIdAsync(own.TrainerId))!, Cancellations.ByTheTrainer(at)).ShouldBeSuccess();
                EnrollmentDomainService.CancelWithItsSession(own, enrollment).ShouldBeSuccess();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change), change, "No such change.");
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    /// <summary>
    /// The make-up class moves a week on while under way, which keeps its guest, and the participant leaves their
    /// own session before the new date.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="scene">The missed class and the host session, whose first class is booked.</param>
    public static async Task LeaveBeforeAnInterruptedMakeUpResumesAsync(SchedulingStore store, MakeUpScene scene)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scene);
        await using var context = store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var at = scene.HostSchedule.StartsAt.AddHours(1);
        var later = OccurrenceSchedule.Create(scene.HostSchedule.StartsAt.AddDays(7), scene.HostSchedule.EndsAt.AddDays(7)).ShouldBeSuccess();
        var host = (await sessions.GetByIdAsync(TrainingSessionId.Create(scene.Host)))!;
        var own = (await sessions.GetByIdAsync(TrainingSessionId.Create(scene.Session)))!;
        var makeUp = context.MakeUps.Single();
        var enrollment = (await new EnrollmentRepository(context).GetByIdAsync(EnrollmentId.Create(scene.Enrollment)))!;
        TrainingSessionPlanningDomainService.RescheduleOccurrence(
            host, (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(host.TrainerId))!, TrainingOccurrenceId.Create(scene.HostClass),
            later, RescheduleReason.Unforeseen, UserId.Generate(), at).ShouldBeSuccess();
        EnrollmentDomainService.MoveMakeUp(host, makeUp, at).ShouldBeSuccess();
        EnrollmentDomainService.Leave(own, enrollment, at).ShouldBeSuccess();
        EnrollmentDomainService.CloseMakeUp(host, makeUp, at).ShouldBeSuccess();
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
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

    // Enrollment closes in twenty days and the refund ends in sixteen, which leaves time to change session in between.
    private static PlannedSession StartingSoon()
    {
        var planned = Sessions.ReadyDraft(schedule: Moments.ScheduleIn(23));
        planned.Session.PublishOnOffer(planned.Calendar, Moments.Now).ShouldBeSuccess();
        return planned;
    }

    /// <summary>
    /// A member who changed session a day after the refund deadline of the one they left, which costs them the refund
    /// of a later withdrawal (FIN-28).
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="member">The member.</param>
    /// <returns>The enrollment left and the one that replaced it.</returns>
    public static async Task<(Guid Left, Guid Held)> TransferredTooLateAsync(SchedulingStore store, UserId member)
    {
        ArgumentNullException.ThrowIfNull(store);
        var source = StartingSoon();
        var destination = Sessions.ReadyDraft(training: source.Session.TrainingId);
        destination.Session.PublishOnOffer(destination.Calendar, Moments.Now).ShouldBeSuccess();
        var left = Enroll(source.Session, member);
        var held = (await EnrollmentDomainService.EnrollAsync(destination.Session, EnrollmentId.Generate(), member, null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now.AddDays(17),
            transferFrom: (source.Session, left))).ShouldBeSuccess();

        await using var context = store.OpenSession();
        foreach (var (session, calendar) in new[] { source, destination })
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
        }

        new EnrollmentRepository(context).Add(left);
        new EnrollmentRepository(context).Add(held);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return (left.Id.Value, held.Id.Value);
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
    /// <param name="first">The account of the first participant, or anybody's.</param>
    /// <param name="training">Its training, or one of its own.</param>
    /// <returns>What was stored.</returns>
    public static async Task<SurveyedSession> SurveyedAsync(SchedulingStore store, TrainerId trainer, int present,
        DateTimeOffset completedAt, UserId? first = null, TrainingId? training = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        var session = Planned(TrainerCalendar.OpenFor(trainer), days: 30, training);
        var enrollments = Enumerable.Range(0, present + 1)
            .Select(rank => Enroll(session, rank == 0 && first is not null ? first : UserId.Generate())).ToArray();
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

    /// <summary>
    /// Stores the answer of a participant to a survey, 5 stars for the trainer and 3 for the training unless told otherwise.
    /// </summary>
    /// <param name="store">The store that holds the survey.</param>
    /// <param name="surveyed">The surveyed session.</param>
    /// <param name="enrollment">The enrollment that answers.</param>
    /// <param name="now">When it answers.</param>
    /// <param name="comment">The comment on the trainer.</param>
    /// <param name="trainerStars">The stars for the trainer.</param>
    /// <param name="trainingStars">The stars for the training.</param>
    /// <param name="trainingComment">The comment on the training.</param>
    /// <returns>The answer stored.</returns>
    public static async Task<FeedbackAnswer> AnswerAsync(SchedulingStore store, SurveyedSession surveyed, Enrollment enrollment,
        DateTimeOffset now, string? comment = null, int trainerStars = 5, int trainingStars = 3, string? trainingComment = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(surveyed);
        await using var context = store.OpenSession();
        var survey = (await new FeedbackSurveyRepository(context).GetBySessionAsync(surveyed.Session.Id))!;
        var sheets = await new AttendanceSheetRepository(context).GetBySessionAsync(surveyed.Session.Id);
        var answer = Surveys.Answered(survey, enrollment, sheets, now, trainerStars, trainingStars, comment, trainingComment);
        new FeedbackAnswerRepository(context).Add(answer);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return answer;
    }

    /// <summary>
    /// Has an administrator remove the answer of a participant for its comment on the trainer, which warns them once more.
    /// </summary>
    /// <param name="store">The store that holds the answer.</param>
    /// <param name="enrollment">The enrollment that answered.</param>
    /// <param name="now">When the administrator decides.</param>
    /// <returns>The answer removed.</returns>
    public static async Task<RemovedAnswer> RemoveAnswerAsync(SchedulingStore store, Enrollment enrollment, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(enrollment);
        await using var context = store.OpenSession();
        var answers = new FeedbackAnswerRepository(context);
        var removedAnswers = new RemovedAnswerRepository(context);
        var answer = (await answers.GetOwnAsync(enrollment.Id, enrollment.Participant))!;
        var removed = Surveys.Removed(answer, now);
        answers.Delete(answer);
        removedAnswers.Add(removed);
        var rights = new FeedbackRightRepository(context);
        if (await rights.GetByAuthorOfAsync(removed) is { } right)
        {
            right.Warn(removed).ShouldBeSuccess();
            rights.Update(right);
        }
        else
        {
            rights.Add(FeedbackRight.OpenWith(removed).ShouldBeSuccess());
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return removed;
    }

    /// <summary>
    /// Stores what counts against a member once an administrator removed one of their answers at each instant.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="member">The member.</param>
    /// <param name="removals">When each answer was removed, in order.</param>
    public static async Task WarnAsync(SchedulingStore store, UserId member, params DateTimeOffset[] removals)
    {
        ArgumentNullException.ThrowIfNull(store);
        await using var context = store.OpenSession();
        new FeedbackRightRepository(context).Add(Surveys.Warned(member, removals));
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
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

    /// <summary>One pass of the reminder worker over the enrollments owed an invitation to confirm (NOT-34).</summary>
    /// <param name="store">The store that holds them.</param>
    /// <param name="now">The instant of the pass.</param>
    /// <returns>A task that completes once the invitations are stored.</returns>
    public static async Task InviteToReconfirmAsync(SchedulingStore store, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(store);
        await using var context = store.OpenSession();
        var invited = await new ReconfirmationInvitations(
                new ReconfirmationQuery(context), Mock.Of<IIntegrationEventPublisher<ISchedulingUnitOfWork>>(),
                new SchedulingUnitOfWork(context), new ManualClock(now))
            .StageDueAsync(100, CancellationToken.None);
        invited.Should().BePositive();
    }

    /// <summary>
    /// A unit of work over a context of the store that somebody commits ahead of. SQLite has no row
    /// version to settle the race, so the first save is answered the conflict SQL Server would raise.
    /// </summary>
    /// <param name="context">The context of the use case that loses.</param>
    /// <param name="overtakenBy">What commits first.</param>
    /// <returns>The unit of work.</returns>
    public static ISchedulingUnitOfWork Overtaken(SchedulingDbContext context, Func<Task> overtakenBy)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(overtakenBy);
        return new OvertakenUnitOfWork(new SchedulingUnitOfWork(context), async () =>
        {
            await overtakenBy();
            throw new ConcurrencyConflictException("Another commit came first.", new InvalidOperationException());
        });
    }

    /// <summary>
    /// Gives one occurrence of a stored session to a colleague, then stores its absence reported again, as a
    /// version before ADR 0214 allowed: the colleague keeps the assignment while a teacher is sought.
    /// </summary>
    /// <param name="store">The store that holds the session and its trainer's calendar.</param>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="occurrenceId">The occurrence nobody covers for certain.</param>
    /// <param name="colleague">The colleague who accepted it.</param>
    /// <param name="now">The instant of the proposal and of its answer.</param>
    /// <returns>A task that completes once the session is stored.</returns>
    public static async Task LeaveCoverUnansweredAsync(
        SchedulingStore store, Guid trainingSessionId, Guid occurrenceId, TrainerId colleague, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(store);
        await using var context = store.OpenSession();
        var calendars = new TrainerCalendarRepository(context);
        var session = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(trainingSessionId)))!;
        var own = (await calendars.GetByTrainerIdAsync(session.TrainerId))!;
        var other = TrainerCalendar.OpenFor(colleague);
        calendars.Add(other);
        TrainingOccurrenceId[] selection = [TrainingOccurrenceId.Create(occurrenceId)];

        TrainingSessionPlanningDomainService.ProposeReplacement(session, other, UserId.Generate(), selection, now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, other, session.Replacements.Single().Id, true, true,
                new Dictionary<TrainerId, TrainerCalendar> { [own.Id] = own }, now, UserId.Generate())
            .ShouldBeSuccess();
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        await context.Set<TrainingOccurrence>().Where(item => item.Id == selection[0])
            .ExecuteUpdateAsync(row => row.SetProperty(item => item.NeedsReplacement, true));
    }

    /// <summary>
    /// Asks a colleague to teach one occurrence of a stored session, and lets them decline.
    /// </summary>
    /// <param name="store">The store that holds the session and its trainer's calendar.</param>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="occurrenceId">The occurrence the colleague will not teach.</param>
    /// <param name="now">The instant of the request and of the answer.</param>
    /// <returns>A task that completes once the answer is stored.</returns>
    public static async Task DeclineCoverAsync(
        SchedulingStore store, Guid trainingSessionId, Guid occurrenceId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(store);
        await using var context = store.OpenSession();
        var session = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(trainingSessionId)))!;
        var colleague = TrainerCalendar.OpenFor(TrainerId.Generate());

        TrainingSessionPlanningDomainService.ProposeReplacement(
                session, colleague, UserId.Generate(), [TrainingOccurrenceId.Create(occurrenceId)], now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, colleague, session.Replacements.Single().Id, false, true,
                new Dictionary<TrainerId, TrainerCalendar>(), now, UserId.Generate())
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

/// <summary>A missed class and the one that may make up for it.</summary>
/// <param name="Enrollment">The absent participant's enrollment.</param>
/// <param name="Session">Their session.</param>
/// <param name="Missed">The missed class.</param>
/// <param name="MissedSchedule">When it took place.</param>
/// <param name="Training">The training of both sessions.</param>
/// <param name="Host">The other session.</param>
/// <param name="HostClass">Its first class.</param>
/// <param name="HostSchedule">When it takes place.</param>
/// <param name="HostTrainer">Its trainer.</param>
public sealed record MakeUpScene(Guid Enrollment, Guid Session, Guid Missed, OccurrenceSchedule MissedSchedule, Guid Training,
    Guid Host, Guid HostClass, OccurrenceSchedule HostSchedule, TrainerId HostTrainer)
{
    /// <summary>The day after the missed class, when the participant asks.</summary>
    public DateTimeOffset Asked => MissedSchedule.EndsAt.AddDays(1);
}
