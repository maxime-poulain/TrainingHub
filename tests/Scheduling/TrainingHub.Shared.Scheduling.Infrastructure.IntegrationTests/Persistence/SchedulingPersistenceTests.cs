using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Retention;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// What only a SQL Server can say about Scheduling's persistence: where the migrations put the
/// model, what the server itself writes, and who loses a race.
/// </summary>
/// <remarks>
/// The mapping's round trips are proven over SQLite, in the unit suite beside this one. These
/// facts are the ones SQLite has no answer to — it has no schema, no <c>rowversion</c> and no
/// <c>datetimeoffset</c> — and every one of them goes through the services the module registers.
/// </remarks>
public sealed class SchedulingPersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    /// <summary>
    /// The migrations put every table in the <c>scheduling</c> schema and record themselves there,
    /// in a history table no other context shares (ADR 0114), the outbox's two (ADR 0132), the
    /// reminder ledgers (ADR 0140, ADR 0221), attendance sheets (ADR 0145), waiting entries (ADR 0172),
    /// temporary trainer assignments (ADR 0183), make-ups (ADR 0200) and feedback surveys (ADR 0220) included.
    /// </summary>
    [Fact]
    public async Task TheMigrations_PutTheTablesAndTheirOwnHistoryInTheSchedulingSchema()
    {
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();

        var tables = await context.Database
            .SqlQuery<string>($"SELECT TABLE_SCHEMA + '.' + TABLE_NAME AS [Value] FROM INFORMATION_SCHEMA.TABLES")
            .ToListAsync();

        tables.Should().BeEquivalentTo(
            "scheduling.TrainingSession",
            "scheduling.TrainingOccurrence",
            "scheduling.TrainerCalendar",
            "scheduling.Enrollment",
            "scheduling.OutboxMessage",
            "scheduling.OutboxMessageConsumer",
            "scheduling.OccurrenceReminder",
            "scheduling.PendingDateFollowUp",
            "scheduling.FeedbackReminder",
            "scheduling.AttendanceSheet",
            "scheduling.FeedbackAnswer",
            "scheduling.CommentReport",
            "scheduling.RemovedAnswer",
            "scheduling.FeedbackRight",
            "scheduling.AuthorSearch",
            "scheduling.FeedbackSurvey",
            "scheduling.MakeUp", "scheduling.RoomClosure",
            "scheduling.WaitingEntry",
            "scheduling.LateApproval",
            "scheduling.TrainerReplacement",
            "scheduling.__EFMigrationsHistory");
    }

    /// <summary>
    /// A session comes back from SQL Server as it was written, with what the server and the
    /// interceptor added: a row version and a creation date.
    /// </summary>
    [Fact]
    public async Task ASession_ComesBackFromSqlServerAsItWasWritten()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        var occurrenceId = session.OnlyOccurrenceId();
        var movedTo = Moments.ScheduleIn(days: 40);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar, occurrenceId, movedTo, RescheduleReason.Unforeseen, UserId.Generate(), Moments.Now)
            .ShouldBeSuccess();
        await AddAsync(session);

        var stored = await ReadAsync(session.Id);

        stored.Status.Should().Be(TrainingSessionStatus.Published);
        stored.Delivery.Should().Be(session.Delivery);
        stored.EnrollmentPeriod.Should().Be(
            session.EnrollmentPeriod,
            "a datetimeoffset(7) column keeps an instant to the tick, offset included");
        stored.Occupancy.Should().Be(session.Occupancy);
        stored.HasEverHadAnEnrollment.Should().BeTrue();
        stored.RowVersion.Should().NotBeEmpty("SQL Server writes the row version on the insert");
        stored.CreatedOn.Should().NotBe(default, "the audit interceptor stamps what this context saves");

        var occurrence = stored.Occurrences.Should().ContainSingle().Which;
        occurrence.Id.Should().Be(occurrenceId);
        occurrence.Schedule.Should().Be(movedTo);
        occurrence.Reschedules.Should().ContainSingle()
            .Which.Reason.Should().Be(RescheduleReason.Unforeseen);
    }

    /// <summary>
    /// Two writers read the same session; the second to commit is refused, even though the two
    /// changed different rows of the aggregate.
    /// </summary>
    [Fact]
    public async Task TwoWritersOfOneSession_TheSecondLosesTheRace()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        await AddAsync(session);

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var firstRepository = first.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var secondRepository = second.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var readByFirst = (await firstRepository.GetByIdAsync(session.Id))!;
        var readBySecond = (await secondRepository.GetByIdAsync(session.Id))!;

        // The first moves the occurrence, the second changes the session itself: no row is
        // written by both, and only the session's version can tell they collided.
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                readByFirst, calendar, readByFirst.OnlyOccurrenceId(), Moments.ScheduleIn(days: 35), Moments.Now)
            .ShouldBeSuccess();
        firstRepository.Update(readByFirst);
        await first.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        readBySecond.ChangeMinimumParticipants(MinimumParticipants.Create(3).ShouldBeSuccess()).ShouldBeSuccess();
        secondRepository.Update(readBySecond);
        var commit = () => second.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        await commit.Should().ThrowAsync<ConcurrencyConflictException>();
    }

    /// <summary>
    /// Two reservations read the same calendar; the second to commit is refused, which is what
    /// keeps two overlapping commitments from both being accepted.
    /// </summary>
    [Fact]
    public async Task TwoReservationsOfOneCalendar_TheSecondLosesTheRace()
    {
        var trainer = TrainerId.Generate();
        await AddAsync(TrainerCalendar.OpenFor(trainer));

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var firstRepository = first.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>();
        var secondRepository = second.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>();
        var readByFirst = (await firstRepository.GetByTrainerIdAsync(trainer))!;
        var readBySecond = (await secondRepository.GetByTrainerIdAsync(trainer))!;

        // The same hours, planned twice: each calendar in memory accepts, having seen nothing of
        // the other.
        TrainingSessionPlanningDomainService.PlanOccurrence(
                Sessions.DraftFor(readByFirst).Session, readByFirst, TrainingOccurrenceId.Generate(),
                Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();
        firstRepository.Update(readByFirst);
        await first.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        TrainingSessionPlanningDomainService.PlanOccurrence(
                Sessions.DraftFor(readBySecond).Session, readBySecond, TrainingOccurrenceId.Generate(),
                Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();
        secondRepository.Update(readBySecond);
        var commit = () => second.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        await commit.Should().ThrowAsync<ConcurrencyConflictException>();
    }

    /// <summary>
    /// USR-18. An enrollment that holds the trainer's account first is read by the class that waited
    /// for it, whether that class is added to a published session or moved within it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEnrollmentThatComesFirst_RefusesTheClassThatWaitedForIt(bool added)
    {
        var attended = Sessions.PublishedOverTwoDays().Session;
        var (taught, calendar) = Sessions.Published();
        await AddAsync(attended);
        await AddAsync(taught);
        await AddAsync(calendar);
        var wanted = Moments.ScheduleIn(days: 31, hours: 1);

        await using var enrolling = database.OpenScope();
        await using var teaching = database.OpenScope();
        var sessions = enrolling.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var stored = (await sessions.GetPublishedAsync(attended.Id))!;
        var enrollment = Enroll(stored, DeliveryChoice.Remote);
        await using var held = await sessions.LockCommitmentsAsync(enrollment.Participant);

        var change = OwnTrainingSessionChange.DecideWithTheCalendarAsync(
            teaching.ServiceProvider.GetRequiredService<ITrainingSessionRepository>(),
            teaching.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>(),
            teaching.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>(), calendar.Id, taught.Id.Value,
            (session, own) => added
                ? TrainingSessionPlanningDomainService.PlanOccurrence(
                    session, own, TrainingOccurrenceId.Generate(), wanted, Moments.Now)
                : TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                    session, own, taught.OnlyOccurrenceId(), wanted, Moments.Now),
            attendance: (enrollment.Participant, commitments => MemberCommitments.Check([wanted], commitments)));
        await Task.Delay(TimeSpan.FromSeconds(1));
        change.IsCompleted.Should().BeFalse("the trainer's account is locked by their enrollment");
        sessions.Update(stored);
        enrolling.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
        await enrolling.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        await held.CommitAsync(CancellationToken.None);

        (await change).ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        (await ReadAsync(taught.Id)).Occurrences.Should().ContainSingle().Which.Schedule.Should().Be(Moments.ScheduleIn(30));
    }

    /// <summary>Even the first reservation is atomic when a single occurrence takes the last slot of a batch.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AConcurrentSingleReservation_RollsBackTheEntireBatch(bool firstReservation)
    {
        var (session, initial) = Sessions.Draft();
        var other = Sessions.DraftFor(initial).Session;
        await AddAsync(session);
        await AddAsync(other);
        if (!firstReservation)
        {
            await AddAsync(initial);
        }

        await using var batch = database.OpenScope();
        var sessions = batch.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var calendars = batch.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>();
        var stale = (await sessions.GetByIdAsync(session.Id))!;
        var version = stale.RowVersion.ToArray();
        var calendar = await calendars.GetByTrainerIdAsync(initial.Id) ?? TrainerCalendar.OpenFor(initial.Id);
        var last = Moments.ScheduleIn(31);
        TrainingSessionPlanningDomainService.AddOccurrences(stale, calendar,
            [Result<OccurrenceSchedule>.Success(Moments.ScheduleIn(30)), Result<OccurrenceSchedule>.Success(last)],
            Moments.Now).ShouldBeSuccess();
        sessions.Update(stale);
        if (firstReservation)
        {
            calendars.Add(calendar);
        }
        else
        {
            calendars.Update(calendar);
        }

        await using var single = database.OpenScope();
        var services = single.ServiceProvider;
        var result = await OwnTrainingSessionChange.DecideWithTheCalendarAsync(
            services.GetRequiredService<ITrainingSessionRepository>(),
            services.GetRequiredService<ITrainerCalendarRepository>(),
            services.GetRequiredService<ISchedulingUnitOfWork>(), initial.Id, other.Id.Value,
            (owner, current) => TrainingSessionPlanningDomainService.PlanOccurrence(
                owner, current, TrainingOccurrenceId.Generate(), last, Moments.Now));
        result.ShouldBeSuccess();

        var commit = () => batch.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        if (firstReservation)
        {
            await commit.Should().ThrowAsync<UniqueConstraintViolationException>();
        }
        else
        {
            await commit.Should().ThrowAsync<ConcurrencyConflictException>();
        }

        var unchanged = await ReadAsync(session.Id);
        unchanged.RowVersion.Should().Equal(version);
        unchanged.Occurrences.Should().BeEmpty();
        await using var fresh = database.OpenScope();
        var stored = await fresh.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>().GetByTrainerIdAsync(initial.Id);
        stored!.Commitments.Single().TrainingSessionId.Should().Be(other.Id);
    }

    /// <summary>Two writers reading the same calendar cannot commit both a block and a conflicting reservation.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeclarationAndAReservation_CompeteForTheSameVersion(bool declarationFirst)
    {
        var trainer = TrainerId.Generate();
        await AddAsync(TrainerCalendar.OpenFor(trainer));
        await using var declaration = database.OpenScope();
        await using var reservation = database.OpenScope();
        var declarations = declaration.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>();
        var reservations = reservation.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>();
        var blocking = (await declarations.GetByTrainerIdAsync(trainer))!;
        var booking = (await reservations.GetByTrainerIdAsync(trainer))!;
        var slot = Moments.ScheduleIn(10);
        var interval = Unavailability.Create(UnavailabilityId.Generate(), slot.StartsAt, slot.EndsAt).ShouldBeSuccess();
        blocking.DeclareUnavailability(interval, Moments.Now).ShouldBeSuccess();
        declarations.Update(blocking);
        TrainingSessionPlanningDomainService.PlanOccurrence(
            Sessions.DraftFor(booking).Session, booking, TrainingOccurrenceId.Generate(), slot, Moments.Now).ShouldBeSuccess();
        reservations.Update(booking);

        var winner = declarationFirst ? declaration.ServiceProvider : reservation.ServiceProvider;
        var loser = declarationFirst ? reservation.ServiceProvider : declaration.ServiceProvider;
        await winner.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        var commit = () => loser.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        await commit.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var check = database.OpenScope();
        var repository = check.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>();
        var stored = (await repository.GetByTrainerIdAsync(trainer))!;
        stored.Unavailabilities.Should().HaveCount(declarationFirst ? 1 : 0);
        stored.Commitments.Should().HaveCount(declarationFirst ? 0 : 1);
    }

    /// <summary>
    /// A trainer has one calendar: a second one opened for the same trainer is refused by the
    /// key, as the violation the application layer knows how to answer.
    /// </summary>
    [Fact]
    public async Task ASecondCalendarForOneTrainer_IsRefusedAsAUniquenessViolation()
    {
        var trainer = TrainerId.Generate();
        await AddAsync(TrainerCalendar.OpenFor(trainer));

        var second = () => AddAsync(TrainerCalendar.OpenFor(trainer));

        await second.Should().ThrowAsync<UniqueConstraintViolationException>();
    }

    /// <summary>The first enrollment and a return to draft cannot both commit from the same version.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyOneOfEnrollmentAndUnpublishCanCommit(bool enrollmentFirst)
    {
        var (session, _) = Sessions.Published();
        await AddAsync(session);
        await using var member = database.OpenScope();
        await using var trainer = database.OpenScope();
        var offered = member.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var owned = trainer.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var enrolling = (await offered.GetPublishedAsync(session.Id))!;
        var unpublishing = (await owned.GetByIdAsync(session.Id))!;
        var enrollment = Enroll(enrolling, DeliveryChoice.Onsite);
        member.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
        offered.Update(enrolling);
        unpublishing.Unpublish(Moments.Now).ShouldBeSuccess();
        owned.Update(unpublishing);

        var winner = enrollmentFirst ? member : trainer;
        var loser = enrollmentFirst ? trainer : member;
        await winner.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        var commit = () => loser.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        await commit.Should().ThrowAsync<ConcurrencyConflictException>();

        var stored = await ReadAsync(session.Id);
        stored.HasEverHadAnEnrollment.Should().Be(enrollmentFirst);
        stored.Status.Should().Be(enrollmentFirst ? TrainingSessionStatus.Published : TrainingSessionStatus.Draft);
        await using var fresh = database.OpenScope();
        var saved = await fresh.ServiceProvider.GetRequiredService<IEnrollmentRepository>().GetByIdAsync(enrollment.Id);
        (saved is not null).Should().Be(enrollmentFirst);
    }

    /// <summary>Asking for the seat already held leaves both SQL Server row versions intact (ENR-29).</summary>
    [Fact]
    public async Task RepeatingASeatRequest_PreservesBothRowVersions()
    {
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid());
        var day = session.Occurrences.First().Id;
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        await AddAsync(session, enrollment);

        await using var request = database.OpenScope();
        var (beforeSession, beforeEnrollment) = await ReadForAChangeAsync(request, session.Id, enrollment.Id);
        var sessionVersion = beforeSession.RowVersion;
        var enrollmentVersion = beforeEnrollment.RowVersion;
        var services = request.ServiceProvider;

        var result = await EnrollmentChange.ChangeSeatAsync(
            services.GetRequiredService<ITrainingSessionRepository>(),
            services.GetRequiredService<IEnrollmentRepository>(),
            services.GetRequiredService<ISchedulingUnitOfWork>(),
            enrollment.Id.Value, day.Value, "Onsite", enrollment.Participant, Moments.Now);

        result.ShouldBeSuccess();
        await using var fresh = database.OpenScope();
        var (afterSession, afterEnrollment) = await ReadForAChangeAsync(fresh, session.Id, enrollment.Id);
        afterSession.RowVersion.Should().Equal(sessionVersion);
        afterEnrollment.RowVersion.Should().Equal(enrollmentVersion);
    }

    /// <summary>
    /// Two remote participants read the same session and ask for the last seat of the room on the
    /// same day. The first to commit is seated; the second loses the race on the session's version,
    /// keeps the seat they had, and is told the room is full when they ask again (ADR 0142).
    /// </summary>
    [Fact]
    public async Task TwoParticipantsChangingToTheLastSeatOfTheRoom_OnlyOneIsSeated()
    {
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var day = session.Occurrences.First().Id;
        Enroll(session, DeliveryChoice.Onsite);
        var winner = Enroll(session, DeliveryChoice.Remote);
        var loser = Enroll(session, DeliveryChoice.Remote);
        await AddAsync(session, winner, loser);

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var (readByFirst, winnerRead) = await ReadForAChangeAsync(first, session.Id, winner.Id);
        var (readBySecond, loserRead) = await ReadForAChangeAsync(second, session.Id, loser.Id);

        // Both saw one seat left in the room, so the domain accepts both: only the session's
        // version can tell that the second decided on a count that was no longer true.
        EnrollmentDomainService.ChangeSeat(readByFirst, winnerRead, day, DeliveryChoice.Onsite, Moments.Now)
            .ShouldBeSuccess();
        EnrollmentDomainService.ChangeSeat(readBySecond, loserRead, day, DeliveryChoice.Onsite, Moments.Now)
            .ShouldBeSuccess();
        await CommitAChangeAsync(first, readByFirst, winnerRead);
        var losingCommit = () => CommitAChangeAsync(second, readBySecond, loserRead);

        await losingCommit.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var again = database.OpenScope();
        var (readAgain, loserReadAgain) = await ReadForAChangeAsync(again, session.Id, loser.Id);
        readAgain.Occurrences.Single(occurrence => occurrence.Id == day).Occupancy.Onsite
            .Should().Be(2, "the room seats the participant who enrolled for it and the one who won the race");
        loserReadAgain.SeatChanges.Should().BeEmpty("a refused commit writes neither aggregate");
        EnrollmentDomainService.ChangeSeat(readAgain, loserReadAgain, day, DeliveryChoice.Onsite, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
    }

    /// <summary>Competing decisions can return one seat only once, whichever commits first.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RefusalAndWithdrawal_OnlyOneCanCommit(bool refusalFirst)
    {
        var (session, _) = Sessions.Published();
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        await AddAsync(session, enrollment);
        await using var trainer = database.OpenScope();
        await using var member = database.OpenScope();
        var (refusing, forTrainer) = await ReadForAChangeAsync(trainer, session.Id, enrollment.Id);
        var (withdrawing, forMember) = await ReadForAChangeAsync(member, session.Id, enrollment.Id);
        var motive = ConductMotive.Create("ArrivesLate", null).ShouldBeSuccess();
        var now = Moments.Now.AddTicks(1);
        EnrollmentDomainService.Refuse(refusing, forTrainer, motive, now).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(withdrawing, forMember, now).ShouldBeSuccess();

        var refusal = () => CommitAChangeAsync(trainer, refusing, forTrainer);
        var withdrawal = () => CommitAChangeAsync(member, withdrawing, forMember);
        await (refusalFirst ? refusal : withdrawal)();
        var losingCommit = refusalFirst ? withdrawal : refusal;
        await losingCommit.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var fresh = database.OpenScope();
        var (saved, ended) = await ReadForAChangeAsync(fresh, session.Id, enrollment.Id);
        saved.Occupancy.Should().Be(SeatOccupancy.Empty);
        ended.RefusalMotive.Should().Be(refusalFirst ? motive : null);
        ended.RefusedAt.Should().Be(refusalFirst ? now : null);
        ended.WithdrawnAt.Should().Be(refusalFirst ? null : now);
        var enrollments = fresh.ServiceProvider.GetRequiredService<IEnrollmentRepository>();
        (await enrollments.WasRefusedAsync(session.Id, enrollment.Participant)).Should().Be(refusalFirst);
    }

    /// <summary>
    /// ENR-68. The trainer approves a break on the dates they read while the class moves. Whichever commits
    /// second is refused, so no approval ever covers a date the participant was not shown.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApprovingABreakAndMovingItsClass_OnlyOneCanCommit(bool approvalFirst)
    {
        var (session, calendar) = Sessions.PublishedWeekly();
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        BreakOccurrence Shown(int day) => BreakOccurrence.Create(days[day].Id, days[day].Schedule.StartsAt).ShouldBeSuccess();
        EnrollmentDomainService.RequestBreak(session, enrollment, [Shown(1), Shown(2)], Shown(3), Moments.Now).ShouldBeSuccess();
        await AddAsync(session, enrollment);
        await using var approving = database.OpenScope();
        await using var moving = database.OpenScope();
        var (readToApprove, toApprove) = await ReadForAChangeAsync(approving, session.Id, enrollment.Id);
        var (readToMove, untouched) = await ReadForAChangeAsync(moving, session.Id, enrollment.Id);
        EnrollmentDomainService.DecideBreak(readToApprove, toApprove, session.TrainerId, Moments.Now, true, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(readToMove, calendar, days[1].Id, Moments.ScheduleIn(38),
            RescheduleReason.Unforeseen, UserId.Generate(), Moments.Now).ShouldBeSuccess();

        var approval = () => CommitAChangeAsync(approving, readToApprove, toApprove);
        var move = () => CommitAChangeAsync(moving, readToMove, untouched);
        await (approvalFirst ? approval : move)();
        await (approvalFirst ? move : approval).Should().ThrowAsync<ConcurrencyConflictException>();

        await using var fresh = database.OpenScope();
        var (saved, stored) = await ReadForAChangeAsync(fresh, session.Id, enrollment.Id);
        stored.ParticipationBreaks.Should().ContainSingle().Which.IsPending.Should().Be(!approvalFirst);
        saved.Occurrences.Should().OnlyContain(day => day.Occupancy.Onsite == 1);
        if (!approvalFirst)
        {
            EnrollmentDomainService.DecideBreak(saved, stored, session.TrainerId, Moments.Now, true, Moments.Now)
                .ShouldContainError(EnrollmentErrorCodes.BreakChanged);
        }
    }

    /// <summary>
    /// Two requests withdraw one enrollment past the former start of a day postponed without a new
    /// date. Both decide on the same read, a second apart, and only the first to commit is stored:
    /// the seat goes back once, at its instant (ENR-10, #309).
    /// </summary>
    [Fact]
    public async Task TwoWithdrawalsPastAPostponedDay_GiveTheSeatBackOnce()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var leaving = Enroll(session, DeliveryChoice.Onsite);
        var staying = Enroll(session, DeliveryChoice.Onsite);
        var postponed = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, postponed.Id, Moments.Now).ShouldBeSuccess();
        await AddAsync(session, leaving, staying);
        var now = postponed.Schedule.StartsAt.AddHours(1);
        await using var oneRequest = database.OpenScope();
        await using var anotherRequest = database.OpenScope();
        var (readByOne, forOne) = await ReadForAChangeAsync(oneRequest, session.Id, leaving.Id);
        var (readByAnother, forAnother) = await ReadForAChangeAsync(anotherRequest, session.Id, leaving.Id);
        EnrollmentDomainService.Withdraw(readByOne, forOne, now).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(readByAnother, forAnother, now.AddSeconds(1)).ShouldBeSuccess();

        await CommitAChangeAsync(oneRequest, readByOne, forOne);
        var losingCommit = () => CommitAChangeAsync(anotherRequest, readByAnother, forAnother);
        await losingCommit.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var fresh = database.OpenScope();
        var (saved, withdrawn) = await ReadForAChangeAsync(fresh, session.Id, leaving.Id);
        saved.Occurrences.Should().OnlyContain(day => day.Occupancy.Onsite == 1, "the participant who stays still holds theirs");
        withdrawn.WithdrawnAt.Should().Be(now);
        EnrollmentDomainService.Withdraw(saved, withdrawn, now).ShouldContainError(EnrollmentErrorCodes.NotActive);
    }

    /// <summary>
    /// ENR-88. A participant shares their needs while the settlement completes the session. Both read
    /// the same versions, so one of them loses, and no request is stored in a completed session.
    /// </summary>
    /// <param name="requestFirst">Whether the request commits before the completion.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARequestAndTheCompletion_NeverLeaveARequestBehind(bool requestFirst)
    {
        var (session, _) = Sessions.Published();
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        await AddAsync(session, enrollment);
        await using var member = database.OpenScope();
        await using var worker = database.OpenScope();
        var (asked, asking) = await ReadForAChangeAsync(member, session.Id, enrollment.Id);
        Accommodations.Ask(asked, asking).ShouldBeSuccess();
        await StageCompletionAsync(worker);
        var request = () => CommitAChangeAsync(member, asked, asking);
        var completion = () => worker.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        await (requestFirst ? request() : completion());
        var losing = requestFirst ? () => completion() : request;
        await losing.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var again = database.OpenScope();
        if (requestFirst)
        {
            await StageCompletionAsync(again);
            await again.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        }

        await using var fresh = database.OpenScope();
        var completed = (await fresh.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().GetByIdAsync(session.Id))!;
        var confirmed = (await fresh.ServiceProvider.GetRequiredService<IEnrollmentRepository>().GetByIdAsync(enrollment.Id))!;
        completed.Status.Should().Be(TrainingSessionStatus.Completed);
        confirmed.AccommodationRequest.Should().BeNull();

        async Task StageCompletionAsync(AsyncServiceScope scope)
        {
            var (current, _) = await ReadForAChangeAsync(scope, session.Id, enrollment.Id);
            current.Complete([session.OnlyOccurrenceId()]).ShouldBeSuccess();
            scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Update(current);
            await new DeleteAccommodationRequestsWhenTrainingSessionCompletedDomainEventHandler(
                    scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>())
                .Handle(current.DomainEvents.OfType<TrainingSessionCompletedDomainEvent>().Single(), CancellationToken.None);
        }
    }

    /// <summary>
    /// ENR-88. An erased account's request still on its way loses to the reaction that rewrites every
    /// enrollment of theirs, a session under way included, although nothing was stored to delete yet.
    /// </summary>
    [Fact]
    public async Task ARequestReadBeforeTheErasure_LosesTheRace()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        await AddAsync(session, enrollment);
        await using var member = database.OpenScope();
        var (asked, asking) = await ReadForAChangeAsync(member, session.Id, enrollment.Id);
        Accommodations.Ask(asked, asking).ShouldBeSuccess();

        await using (var consumer = database.OpenScope())
        {
            var services = consumer.ServiceProvider;
            await new WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler(services.GetRequiredService<IEnrollmentRepository>(),
                    services.GetRequiredService<ITrainingSessionRepository>(), services.GetRequiredService<IMakeUpRepository>(),
                    services.GetRequiredService<ISchedulingUnitOfWork>(), new ClockAt(Moments.Now.AddDays(30).AddHours(1)))
                .HandleAsync(new AccountErasedIntegrationEvent(enrollment.Participant.Value, "erased@example.com", "erased@example.com", null),
                    CancellationToken.None);
        }

        var request = () => CommitAChangeAsync(member, asked, asking);
        await request.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var fresh = database.OpenScope();
        var (_, stored) = await ReadForAChangeAsync(fresh, session.Id, enrollment.Id);
        stored.AccommodationRequest.Should().BeNull();
    }

    private sealed class ClockAt(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>A worker that read before a withdrawal cannot overwrite the saved seat and verdict.</summary>
    [Fact]
    public async Task SettleEnrollment_AWithdrawalCommitsFirst_TheStaleWorkerLosesTheRace()
    {
        var (session, calendar) = Sessions.Published();
        var leaving = Enroll(session, DeliveryChoice.Onsite);
        var staying = Enroll(session, DeliveryChoice.Onsite);
        await AddAsync(session, leaving, staying);
        var close = session.EnrollmentPeriod!.ClosesAt;

        await using var worker = database.OpenScope();
        await using var member = database.OpenScope();
        var repository = worker.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var stale = (await repository.GetByIdAsync(session.Id))!;
        var (current, enrollment) = await ReadForAChangeAsync(member, session.Id, leaving.Id);
        TrainingSessionPlanningDomainService.SettleEnrollment(stale, calendar, close).ShouldBeSuccess();
        repository.Update(stale);

        EnrollmentDomainService.Withdraw(current, enrollment, close.AddSeconds(5)).ShouldBeSuccess();
        await CommitAChangeAsync(member, current, enrollment);
        var commit = () => worker.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        await commit.Should().ThrowAsync<ConcurrencyConflictException>();
        await using var again = database.OpenScope();
        var (saved, withdrawn) = await ReadForAChangeAsync(again, session.Id, leaving.Id);
        saved.EnrollmentSettled.Should().BeTrue();
        saved.Occupancy.Total.Should().Be(1);
        withdrawn.WithdrawnAt.Should().Be(close.AddSeconds(5));
    }

    /// <summary>SQL Server counts one enrollment when its last scheduled occurrence reaches the cutoff, and never as undated.</summary>
    [Fact]
    public async Task RetentionReport_UsesTheLastOccurrenceAndCountsTheEnrollmentOnlyOnce()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        var cutoff = session.Occurrences.Max(day => day.Schedule.EndsAt).AddMonths(24);
        await using var review = database.OpenScope();
        var report = review.ServiceProvider.GetRequiredService<ParticipantRetentionBatch>();
        var before = cutoff.AddTicks(-1);
        var beforeCount = await report.CountRetainedEnrollmentsAsync(before);
        var cutoffCount = await report.CountRetainedEnrollmentsAsync(cutoff);
        var undatedCount = await report.CountUndatedEnrollmentsAsync();

        await AddAsync(session, enrollment);

        (await report.CountRetainedEnrollmentsAsync(before)).Should().Be(beforeCount);
        (await report.CountRetainedEnrollmentsAsync(cutoff)).Should().Be(cutoffCount + 1);
        (await report.CountUndatedEnrollmentsAsync()).Should().Be(undatedCount, "the enrollment has a known end");
    }

    /// <summary>
    /// SQL Server finds an enrollment due for unlinking 31 days after its last occurrence's 24 months,
    /// not as they close nor a tick before the 31 days are over (ADR 0184).
    /// </summary>
    [Fact]
    public async Task UnlinkingDue_UsesTheLastOccurrenceAndWaits31DaysAfterTheWindow()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        await AddAsync(session, enrollment);
        var closes = session.Occurrences.Max(day => day.Schedule.EndsAt).AddMonths(ParticipantRetention.EnrollmentMonths);
        var due = closes.AddDays(ParticipantRetention.UnlinkingGraceDays);
        await using var review = database.OpenScope();
        var batch = review.ServiceProvider.GetRequiredService<ParticipantRetentionBatch>();

        (await batch.UnlinkingDueIdsAsync(closes, CancellationToken.None)).Should().NotContain(enrollment.Id);
        (await batch.UnlinkingDueIdsAsync(due.AddTicks(-1), CancellationToken.None)).Should().NotContain(enrollment.Id);
        (await batch.UnlinkingDueIdsAsync(due, CancellationToken.None)).Should().Contain(enrollment.Id);
    }

    /// <summary>SQL Server counts an enrollment whose session is missing as undated, and never as retained.</summary>
    [Fact]
    public async Task RetentionReport_CountsAnEnrollmentWithNoKnownEndApart()
    {
        var (session, _) = Sessions.Published();
        var orphan = Enroll(session, DeliveryChoice.Onsite);
        var later = session.Occurrences.Single().Schedule.EndsAt.AddYears(10);
        await using var review = database.OpenScope();
        var report = review.ServiceProvider.GetRequiredService<ParticipantRetentionBatch>();
        var retainedCount = await report.CountRetainedEnrollmentsAsync(later);
        var undatedCount = await report.CountUndatedEnrollmentsAsync();

        // A legacy enrollment whose session was never stored: nothing says when it ended.
        await using (var write = database.OpenScope())
        {
            write.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(orphan);
            await write.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        }

        (await report.CountUndatedEnrollmentsAsync()).Should().Be(undatedCount + 1);
        (await report.CountRetainedEnrollmentsAsync(later)).Should().Be(retainedCount);
    }

    private static Enrollment Enroll(TrainingSession session, DeliveryChoice seat)
        => EnrollmentDomainService.EnrollAsync(
                session,
                EnrollmentId.Generate(),
                UserId.Generate(),
                null,
                seat,
                new ParticipantVerifications(),
                new EnrollmentQuestions(),
                Moments.Now)
            .GetAwaiter().GetResult()
            .ShouldBeSuccess();

    private async Task AddAsync(TrainingSession session, params Enrollment[] enrollments)
    {
        await using var scope = database.OpenScope();
        scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Add(session);
        var repository = scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>();
        Array.ForEach(enrollments, repository.Add);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private static async Task<(TrainingSession Session, Enrollment Enrollment)> ReadForAChangeAsync(
        AsyncServiceScope scope,
        TrainingSessionId sessionId,
        EnrollmentId enrollmentId)
        => ((await scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().GetPublishedAsync(sessionId))!,
            (await scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().GetByIdAsync(enrollmentId))!);

    private static async Task CommitAChangeAsync(AsyncServiceScope scope, TrainingSession session, Enrollment enrollment)
    {
        scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Update(session);
        scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Update(enrollment);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private async Task AddAsync(TrainingSession session)
    {
        await using var scope = database.OpenScope();
        scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Add(session);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private async Task AddAsync(TrainerCalendar calendar)
    {
        await using var scope = database.OpenScope();
        scope.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>().Add(calendar);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private async Task<TrainingSession> ReadAsync(TrainingSessionId id)
    {
        await using var scope = database.OpenScope();

        return (await scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().GetByIdAsync(id))!;
    }

    /// <summary>Two owners of stale copies race for one offer. The losing write leaves no extra enrollment.</summary>
    [Fact]
    public async Task TwoAcceptancesOfOneOffer_OnlyOneEnrollmentCommits()
    {
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var member = UserId.Generate();
        var seated = Enroll(session, DeliveryChoice.Onsite);
        var other = Enroll(session, DeliveryChoice.Onsite);
        var remote = Enroll(session, DeliveryChoice.Remote);
        (await EnrollmentDomainService.JoinWaitingListAsync(session, member, null,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, seated, Moments.Now).ShouldBeSuccess();
        var id = session.WaitingEntries.Single().Id;
        await AddAsync(session, seated, other, remote);

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var (winner, remoteRead) = await ReadForAChangeAsync(first, session.Id, remote.Id);
        var (loser, _) = await ReadForAChangeAsync(second, session.Id, remote.Id);
        winner.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        EnrollmentDomainService.ChangeSeat(winner, remoteRead, winner.Occurrences.First().Id, DeliveryChoice.Onsite, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);

        async Task StageAsync(AsyncServiceScope scope, TrainingSession current)
        {
            var enrollment = (await EnrollmentDomainService.EnrollAsync(current, EnrollmentId.Generate(), member, null,
                DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now, offerId: id))
                .ShouldBeSuccess();
            scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Update(current);
            scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
        }

        await StageAsync(first, winner);
        await StageAsync(second, loser);
        await first.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        var save = () => second.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        await save.Should().ThrowAsync<Exception>()
            .Where(exception => exception is ConcurrencyConflictException || exception is UniqueConstraintViolationException);

        var stored = await ReadAsync(session.Id);
        stored.WaitingEntries.Should().BeEmpty();
        stored.Occurrences.Should().OnlyContain(day => day.Occupancy.Onsite == 2);
        await using var check = database.OpenScope();
        (await check.ServiceProvider.GetRequiredService<IEnrollmentRepository>().GetConfirmedByParticipantAsync(member))
            .Should().ContainSingle();
    }

    /// <summary>
    /// AC-WAI-04. A member accepts their held seat at its last instant while somebody else enrolls directly, or
    /// moves into the room, as the offer ends. Until then the rival is refused by what they read. From then on
    /// both decide on the same version of the session, and the second commit writes nothing.
    /// </summary>
    /// <param name="rivalEnrolls">Whether the rival enrolls, or already follows remotely and changes seat.</param>
    /// <param name="acceptedFirst">Whether the acceptance commits first.</param>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AcceptanceAndARivalForTheRoom_OnlyOneTakesTheHeldSeat(bool rivalEnrolls, bool acceptedFirst)
    {
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var day = session.Occurrences.MinBy(item => item.Schedule.StartsAt)!.Id;
        var leaving = Enroll(session, DeliveryChoice.Onsite);
        var seated = Enroll(session, DeliveryChoice.Onsite);
        var remote = Enroll(session, DeliveryChoice.Remote);
        var member = UserId.Generate();
        var newcomer = UserId.Generate();
        (await EnrollmentDomainService.JoinWaitingListAsync(session, member, null,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, leaving, Moments.Now).ShouldBeSuccess();
        var offer = session.WaitingEntries.Single();
        var deadline = offer.ExpiresAt!.Value;
        await AddAsync(session, leaving, seated, remote);

        Task<Result> AcceptAsync(AsyncServiceScope scope) => StageEnrollmentAsync(scope, session.Id, member, deadline.AddTicks(-1), offer.Id);

        async Task<Result> CompeteAsync(AsyncServiceScope scope, DateTimeOffset now)
        {
            if (rivalEnrolls)
            {
                return await StageEnrollmentAsync(scope, session.Id, newcomer, now);
            }

            var (read, moving) = await ReadForAChangeAsync(scope, session.Id, remote.Id);
            var result = EnrollmentDomainService.ChangeSeat(read, moving, day, DeliveryChoice.Onsite, now);
            scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Update(read);
            scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Update(moving);

            return result;
        }

        await using (var early = database.OpenScope())
        {
            (await CompeteAsync(early, deadline.AddTicks(-1))).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        }

        // Neither has committed when the other decides, so both find the seat free.
        await using var accepting = database.OpenScope();
        await using var competing = database.OpenScope();
        (await AcceptAsync(accepting)).ShouldBeSuccess();
        (await CompeteAsync(competing, deadline)).ShouldBeSuccess();
        var (winner, loser) = acceptedFirst ? (accepting, competing) : (competing, accepting);
        await winner.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        var late = () => loser.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        await late.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var again = database.OpenScope();
        var enrollments = again.ServiceProvider.GetRequiredService<IEnrollmentRepository>();
        var (stored, unmoved) = await ReadForAChangeAsync(again, session.Id, remote.Id);
        stored.Occurrences.Single(item => item.Id == day).Occupancy.Onsite.Should().Be(2, "the room has two seats");
        (await enrollments.GetConfirmedByParticipantAsync(member)).Should().HaveCount(acceptedFirst ? 1 : 0);
        (await enrollments.GetConfirmedByParticipantAsync(newcomer)).Should().HaveCount(rivalEnrolls && !acceptedFirst ? 1 : 0);
        unmoved.SeatChanges.Should().HaveCount(rivalEnrolls || acceptedFirst ? 0 : 1);
        await using var retry = database.OpenScope();
        (await (acceptedFirst ? CompeteAsync(retry, deadline) : AcceptAsync(retry))).ShouldBeFailure();
    }

    // Reads the session, enrolls in its room and leaves the commit to the caller.
    private static async Task<Result> StageEnrollmentAsync(
        AsyncServiceScope scope, TrainingSessionId sessionId, UserId member, DateTimeOffset now, WaitingEntryId? offer = null)
    {
        var sessions = scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var session = (await sessions.GetPublishedAsync(sessionId))!;
        var enrollmentResult = await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), member, null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), now, offerId: offer);

        return enrollmentResult.Match(
            enrollment =>
            {
                sessions.Update(session);
                scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
                return Result.Success();
            },
            Result.Failure);
    }
}
