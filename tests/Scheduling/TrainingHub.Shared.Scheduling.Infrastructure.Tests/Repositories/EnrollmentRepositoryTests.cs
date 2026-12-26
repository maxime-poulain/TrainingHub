using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Retention;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// The enrollment's mapping and named questions, each judged on what a second session reads back
/// (ADR 0127).
/// </summary>
public sealed class EnrollmentRepositoryTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>A withdrawn episode expires from the count while the newer one remains visible.</summary>
    [Fact]
    public async Task ExpiryPrecedesPagingAndKeepsTheOriginalPrice()
    {
        var session = await APublishedSessionAsync();
        var participant = UserId.Generate();
        var withdrawn = await EnrollAsync(session, participant);
        await WithdrawAsync(session, withdrawn.Id);
        var held = await EnrollAsync(session, participant);
        var now = Moments.Now.AddMonths(24);
        var page = await ReadAsync(repository => repository.GetPageByParticipantAsync(
            participant, new PageRequest { PageSize = 1 }, now));
        page.TotalCount.Should().Be(1);
        page.Items.Should().ContainSingle().Which.Id.Should().Be(held.Id);
        var second = await ReadAsync(repository => repository.GetPageByParticipantAsync(
            participant, new PageRequest { Page = 2, PageSize = 1 }, now));
        second.Items.Should().BeEmpty();
        second.TotalCount.Should().Be(1);
        (await ReadAsync(repository => repository.GetByIdAsync(withdrawn.Id)))!.AgreedPrice.Should().Be(withdrawn.AgreedPrice);
    }

    /// <summary>Only a known end starts the clock. An unknown end is counted apart. The report counts enrollments, without reading their details.</summary>
    [Fact]
    public async Task RetentionReport_CountsEachEnrollmentOnceAndKeepsItsEvidence()
    {
        var (session, first, second) = await APublishedSessionOverTwoDaysAsync();
        var participant = UserId.Generate();
        var withdrawn = await EnrollAsync(session, participant);
        await WithdrawAsync(session, withdrawn.Id);
        var held = await EnrollAsync(session, participant, seat: DeliveryChoice.Remote);
        await ChangeSeatAsync(session, held.Id, first, DeliveryChoice.Onsite, Moments.Now.AddDays(1));
        await ChangeSeatAsync(session, held.Id, second, DeliveryChoice.Onsite, Moments.Now.AddDays(2));

        // A legacy enrollment whose session is missing has no reliable deadline.
        await using (var setup = _store.OpenSession())
        {
            new EnrollmentRepository(setup).Add(PublishedSessions.Enroll(Sessions.Published().Session, UserId.Generate()));
            await new SchedulingUnitOfWork(setup).SaveChangesAsync();
        }

        var lastEnd = (await ReadSessionAsync(session)).Occurrences.Max(day => day.Schedule.EndsAt);
        var cutoff = lastEnd.AddMonths(24);
        (await CountRetainedAsync(Moments.Now.AddMonths(24).AddTicks(-1))).Should().Be(0);
        (await CountRetainedAsync(Moments.Now.AddMonths(24))).Should().Be(1);
        (await CountRetainedAsync(cutoff.AddTicks(-1))).Should().Be(1);
        (await CountRetainedAsync(cutoff.ToOffset(TimeSpan.FromHours(2)))).Should().Be(2);
        (await CountRetainedAsync(cutoff)).Should().Be(2);
        await using (var review = _store.OpenSession())
        {
            var batch = new ParticipantRetentionBatch(review, new AttendanceSheetRepository(review),
                new EnrollmentRepository(review), new FeedbackAnswerRepository(review),
                new RemovedAnswerRepository(review), new FeedbackRightRepository(review), new SchedulingUnitOfWork(review));
            (await batch.CountUndatedEnrollmentsAsync()).Should().Be(1, "only the legacy enrollment has no known end");
        }

        var stored = (await ReadAsync(repository => repository.GetByIdAsync(held.Id)))!;
        stored.Participant.Should().Be(participant);
        stored.SeatChanges.Should().HaveCount(2);
        stored.AgreedPrice.Should().Be(held.AgreedPrice);
    }

    /// <summary>A leap-day refusal reaches its two-year anniversary on February 28 at the same UTC time.</summary>
    [Fact]
    public async Task RetentionReport_RespectsTheLeapDayAnniversary()
    {
        var session = PublishedSessions.Planned(TrainerCalendar.OpenFor(TrainerId.Generate()), days: 1100);
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        var refusedAt = new DateTimeOffset(2028, 2, 29, 15, 0, 0, TimeSpan.Zero);
        var motive = ConductMotive.Create("ArrivesLate", null).ShouldBeSuccess();
        EnrollmentDomainService.Refuse(session, enrollment, motive, refusedAt).ShouldBeSuccess();
        await using (var setup = _store.OpenSession())
        {
            new TrainingSessionRepository(setup).Add(session);
            new EnrollmentRepository(setup).Add(enrollment);
            await new SchedulingUnitOfWork(setup).SaveChangesAsync();
        }

        var cutoff = refusedAt.AddMonths(24);
        (await CountRetainedAsync(cutoff.AddTicks(-1))).Should().Be(0);
        (await CountRetainedAsync(cutoff)).Should().Be(1);
        (await ReadAsync(repository => repository.GetByIdAsync(enrollment.Id)))!.RefusalMotive.Should().Be(motive);
    }

    /// <summary>
    /// Refusals on February 28 and 29, 2028 both close their window on February 28, 2030 and are due
    /// for unlinking 31 days later, on March 31, at the same UTC time, never as the window closes (ADR 0184).
    /// A leap-day refusal later in the day waits for its own time on both dates.
    /// </summary>
    [Fact]
    public async Task UnlinkingDue_Waits31DaysAfterTheLeapDayAnniversary()
    {
        var ids = new List<EnrollmentId>();
        DateTimeOffset[] refusals =
        [
            new(2028, 2, 28, 15, 0, 0, TimeSpan.Zero),
            new(2028, 2, 29, 15, 0, 0, TimeSpan.Zero),
            new(2028, 2, 29, 20, 0, 0, TimeSpan.Zero),
        ];
        foreach (var refusedAt in refusals)
        {
            var session = PublishedSessions.Planned(TrainerCalendar.OpenFor(TrainerId.Generate()), days: 1100);
            var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
            EnrollmentDomainService.Refuse(session, enrollment, ConductMotive.Create("ArrivesLate", null).ShouldBeSuccess(), refusedAt)
                .ShouldBeSuccess();
            await using var setup = _store.OpenSession();
            new TrainingSessionRepository(setup).Add(session);
            new EnrollmentRepository(setup).Add(enrollment);
            await new SchedulingUnitOfWork(setup).SaveChangesAsync();
            ids.Add(enrollment.Id);
        }

        var closes = new DateTimeOffset(2030, 2, 28, 15, 0, 0, TimeSpan.Zero);
        var due = new DateTimeOffset(2030, 3, 31, 15, 0, 0, TimeSpan.Zero);

        var lateDue = due.AddHours(5);

        (await CountRetainedAsync(closes)).Should().Be(2);
        (await CountRetainedAsync(closes.AddHours(5))).Should().Be(3);
        (await UnlinkingDueAsync(closes)).Should().BeEmpty();
        (await UnlinkingDueAsync(due.AddTicks(-1))).Should().BeEmpty();
        (await UnlinkingDueAsync(due)).Should().BeEquivalentTo(ids.Take(2));
        (await UnlinkingDueAsync(lateDue.AddTicks(-1))).Should().BeEquivalentTo(ids.Take(2));
        (await UnlinkingDueAsync(lateDue)).Should().BeEquivalentTo(ids);
    }

    private async Task<IReadOnlyList<EnrollmentId>> UnlinkingDueAsync(DateTimeOffset now)
    {
        await using var context = _store.OpenSession();
        var batch = new ParticipantRetentionBatch(context, new AttendanceSheetRepository(context),
            new EnrollmentRepository(context), new FeedbackAnswerRepository(context),
                new RemovedAnswerRepository(context), new FeedbackRightRepository(context), new SchedulingUnitOfWork(context));
        var ids = await batch.UnlinkingDueIdsAsync(now, CancellationToken.None);
        // Nothing here is held or unlinked yet, so every due key still names its participant.
        (await batch.CountUnlinkingDueEnrollmentsAsync(now, [])).Should().Be((ids.Count, 0));
        return ids;
    }

    private async Task<int> CountRetainedAsync(DateTimeOffset now)
    {
        await using var context = _store.OpenSession();
        var batch = new ParticipantRetentionBatch(context, new AttendanceSheetRepository(context),
            new EnrollmentRepository(context), new FeedbackAnswerRepository(context),
                new RemovedAnswerRepository(context), new FeedbackRightRepository(context), new SchedulingUnitOfWork(context));
        var count = await batch.CountRetainedEnrollmentsAsync(now);
        context.ChangeTracker.Entries().Should().BeEmpty();
        return count;
    }

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// An enrollment comes back as it was written: its session, participant, seat, the price it
    /// agreed to and when, and no title when it kept none.
    /// </summary>
    [Fact]
    public async Task AnEnrollment_ComesBackAsItWasWritten()
    {
        var session = await APublishedSessionAsync();
        var participant = UserId.Create(Guid.NewGuid());

        var enrollment = await EnrollAsync(session, participant);

        var stored = (await ReadAsync(repository => repository.GetByIdAsync(enrollment.Id)))!;
        stored.TrainingSessionId.Should().Be(session);
        stored.Participant.Should().Be(participant);
        stored.Seat.Should().Be(DeliveryChoice.Onsite);
        stored.AgreedPrice.Should().Be(Prices.Standard);
        stored.EnrolledAt.Should().Be(Moments.Now);
        stored.Status.Should().Be(EnrollmentStatus.Confirmed);
        stored.WithdrawnAt.Should().BeNull();
        stored.RefusedAt.Should().BeNull();
        stored.RefusalMotive.Should().BeNull();
        stored.SeatChanges.Should().BeEmpty();
        stored.AgreedTitle.Should().BeNull();
        stored.PrerequisitesDeclaration.Should().BeNull();
    }

    /// <summary>
    /// A declaration comes back with its text and its instant, and a withdrawal saved afterwards
    /// leaves it on the row (ENR-93).
    /// </summary>
    [Fact]
    public async Task ADeclaration_ComesBackWithItsTextAndInstant_AndOutlivesAWithdrawal()
    {
        var session = await APublishedSessionAsync();
        var enrollment = await EnrollAsync(session, UserId.Generate(), prerequisites: Prerequisites.Of("Basic SQL"));

        await WithdrawAsync(session, enrollment.Id);

        var stored = (await ReadAsync(repository => repository.GetByIdAsync(enrollment.Id)))!;
        stored.Status.Should().Be(EnrollmentStatus.Withdrawn);
        stored.PrerequisitesDeclaration.Should()
            .Be(PrerequisitesDeclaration.Create("Basic SQL", Moments.Now).ShouldBeSuccess());
    }

    /// <summary>A stored text the domain refuses fails the read and names its column.</summary>
    [Fact]
    public async Task AStoredDeclarationTheDomainRefuses_FailsTheRead_NamingTheColumn()
    {
        var session = await APublishedSessionAsync();
        var enrollment = await EnrollAsync(session, UserId.Generate(), prerequisites: Prerequisites.Of("Basic SQL"));
        var tooLong = new string('a', StatedPrerequisites.MaximumLength + 1);
        await _store.ExecuteAsync($"""UPDATE "Enrollment" SET "ConfirmedPrerequisites" = {tooLong}""");

        var read = () => ReadAsync(repository => repository.GetByIdAsync(enrollment.Id));

        (await read.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage("The stored ConfirmedPrerequisites is one the domain refuses*");
    }

    /// <summary>
    /// The title an enrollment keeps comes back as the Catalog stated it, capitals included, and a
    /// withdrawal saved afterwards leaves it on the row (ADR 0185).
    /// </summary>
    [Fact]
    public async Task TheTitleAnEnrollmentKeeps_ComesBackAsItWasStated_AndOutlivesAWithdrawal()
    {
        var session = await APublishedSessionAsync();
        var title = AgreedTitle.Create("Practical DDD").ShouldBeSuccess();

        var enrollment = await EnrollAsync(session, UserId.Generate(), agreedTitle: title);

        var stored = (await ReadAsync(repository => repository.GetByIdAsync(enrollment.Id)))!;
        stored.AgreedTitle.Should().Be(title);
        stored.AgreedTitle!.Value.Should().Be("Practical DDD");

        await WithdrawAsync(session, enrollment.Id);

        var withdrawn = (await ReadAsync(repository => repository.GetByIdAsync(enrollment.Id)))!;
        withdrawn.Status.Should().Be(EnrollmentStatus.Withdrawn);
        withdrawn.AgreedTitle!.Value.Should().Be("Practical DDD");
    }

    /// <summary>
    /// A stored title the domain refuses fails the read and names its column, rather than coming
    /// back as an enrollment that kept none.
    /// </summary>
    [Fact]
    public async Task AStoredTitleTheDomainRefuses_FailsTheRead_NamingTheColumn()
    {
        var session = await APublishedSessionAsync();
        var enrollment = await EnrollAsync(
            session, UserId.Generate(), agreedTitle: AgreedTitle.Create("Practical DDD").ShouldBeSuccess());
        var tooLong = new string('a', AgreedTitle.MaximumLength + 1);
        await _store.ExecuteAsync($"""UPDATE "Enrollment" SET "AgreedTitle" = {tooLong}""");

        var read = () => ReadAsync(repository => repository.GetByIdAsync(enrollment.Id));

        (await read.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage("The stored AgreedTitle is one the domain refuses*");
    }

    /// <summary>Only the confidential reason expires after a year. Admission checks outlive the list.</summary>
    [Fact]
    public async Task ARefusal_ExpiresFromTheListWithoutAllowingReEnrollment()
    {
        // Keep admission open beyond both deadlines so a closed period cannot mask a lost refusal.
        var planned = Sessions.Published();
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(planned.Session, planned.Calendar,
            planned.Session.OnlyOccurrenceId(), Moments.ScheduleIn(800), Moments.Now).ShouldBeSuccess();
        var period = EnrollmentPeriod.Create(Moments.Now, Moments.Now.AddMonths(25)).ShouldBeSuccess();
        planned.Session.ChangeEnrollmentPeriod(period, Moments.Now).ShouldBeSuccess();
        var session = (await StoreAsync(planned)).Id;
        var participant = UserId.Generate();
        var enrollment = await EnrollAsync(session, participant);
        var refusedAt = Moments.Now.AddDays(2);
        var motive = ConductMotive.Create("Other", " A private explanation ").ShouldBeSuccess();
        await using (var context = _store.OpenSession())
        {
            var sessions = new TrainingSessionRepository(context);
            var enrollments = new EnrollmentRepository(context);
            var published = (await sessions.GetPublishedAsync(session))!;
            var confirmed = (await enrollments.GetByIdAsync(enrollment.Id))!;
            EnrollmentDomainService.Refuse(published, confirmed, motive, refusedAt).ShouldBeSuccess();
            sessions.Update(published);
            enrollments.Update(confirmed);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await ReadSessionAsync(session)).Occupancy.Should().Be(SeatOccupancy.Empty);
        (await ReadAsync(repository => repository.GetParticipantsBySessionAsync(session))).Should().BeEmpty();
        (await ReadAsync(repository => repository.HoldsASeatAsync(session, participant))).Should().BeFalse();
        await using (var context = _store.OpenSession())
        {
            var enrollments = new EnrollmentRepository(context);
            var stored = (await enrollments.GetByIdAsync(enrollment.Id))!;
            stored.RefusalMotive.Should().Be(motive);
            stored.RefusedAt.Should().Be(refusedAt);
            stored.RemoveExpiredRefusalMotive(refusedAt.AddMonths(12)).ShouldBeSuccess();
            enrollments.Update(stored);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var cutoff = refusedAt.AddMonths(24);
        var visible = await ReadAsync(repository => repository.GetPageByParticipantAsync(
            participant, new PageRequest(), cutoff.AddSeconds(-1)));
        var refused = visible.Items.Should().ContainSingle().Which;
        refused.Status.Should().Be(EnrollmentStatus.Refused);
        refused.RefusedAt.Should().Be(refusedAt);
        refused.RefusalMotive.Should().BeNull();
        refused.RefusalRefundDue.Should().Be(enrollment.AgreedPrice);
        var expired = await ReadAsync(repository => repository.GetPageByParticipantAsync(
            participant, new PageRequest(), cutoff));
        expired.TotalCount.Should().Be(0);
        (await ReadAsync(repository => repository.WasRefusedAsync(session, participant))).Should().BeTrue();
        (await ReadAsync(repository => repository.WasRefusedAsync(session, UserId.Generate()))).Should().BeFalse();
        (await ReadAsync(repository => repository.WasRefusedAsync(TrainingSessionId.Generate(), participant))).Should().BeFalse();

        await using var retry = _store.OpenSession();
        var open = (await new TrainingSessionRepository(retry).GetPublishedAsync(session))!;
        var result = await EnrollmentDomainService.EnrollAsync(open, EnrollmentId.Generate(), participant,
            null, DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentRepository(retry), cutoff);
        result.ShouldContainError(EnrollmentErrorCodes.RefusedByTheTrainer);
        open.Occupancy.Should().Be(SeatOccupancy.Empty);
    }

    /// <summary>February 29 cannot restore an expired refusal or hide one expiring on March 1.</summary>
    [Fact]
    public async Task AnExpiredRefusal_DoesNotReappearOnLeapDay()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = PublishedSessions.Planned(calendar, days: 1100);
        var earlier = PublishedSessions.Enroll(session, UserId.Generate());
        var later = PublishedSessions.Enroll(session, UserId.Generate());
        var motive = ConductMotive.Create("ArrivesLate", null).ShouldBeSuccess();
        var refusedAt = new DateTimeOffset(2030, 2, 28, 15, 0, 0, TimeSpan.Zero);
        EnrollmentDomainService.Refuse(session, earlier, motive, refusedAt).ShouldBeSuccess();
        EnrollmentDomainService.Refuse(session, later, motive, refusedAt.AddHours(9)).ShouldBeSuccess();
        await using (var context = _store.OpenSession())
        {
            new TrainingSessionRepository(context).Add(session);
            var enrollments = new EnrollmentRepository(context);
            enrollments.Add(earlier);
            enrollments.Add(later);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var leapDay = new DateTimeOffset(2032, 2, 29, 0, 0, 0, TimeSpan.Zero);
        var expired = await ReadAsync(repository => repository.GetPageByParticipantAsync(
            earlier.Participant, new PageRequest(), leapDay));
        var visible = await ReadAsync(repository => repository.GetPageByParticipantAsync(
            later.Participant, new PageRequest(), leapDay));

        expired.TotalCount.Should().Be(0);
        expired.Items.Should().BeEmpty();
        visible.Items.Should().ContainSingle().Which.Id.Should().Be(later.Id);
        (await CountRetainedAsync(leapDay)).Should().Be(1);
    }

    /// <summary>
    /// A change of seat comes back with its enrollment, and the day it is for counts it, while the
    /// other day and the session's own count stay as they were (ADR 0142).
    /// </summary>
    [Fact]
    public async Task AChangeOfSeat_ComesBackWithItsEnrollment_AndIsCountedOnItsDayAlone()
    {
        var (session, firstDay, secondDay) = await APublishedSessionOverTwoDaysAsync();
        var enrollment = await EnrollAsync(session, UserId.Create(Guid.NewGuid()), seat: DeliveryChoice.Remote);
        var changedAt = Moments.Now.AddDays(1);

        await ChangeSeatAsync(session, enrollment.Id, firstDay, DeliveryChoice.Onsite, changedAt);

        var stored = (await ReadAsync(repository => repository.GetByIdAsync(enrollment.Id)))!;
        stored.Seat.Should().Be(DeliveryChoice.Remote);
        var change = stored.SeatChanges.Should().ContainSingle().Which;
        change.TrainingOccurrenceId.Should().Be(firstDay);
        change.PreviousSeat.Should().Be(DeliveryChoice.Remote);
        change.NewSeat.Should().Be(DeliveryChoice.Onsite);
        change.ChangedAt.Should().Be(changedAt);
        var storedSession = await ReadSessionAsync(session);
        (storedSession.Occupancy.Onsite, storedSession.Occupancy.Remote).Should().Be((0, 1));
        SeatsOf(storedSession.Occurrences.Single(day => day.Id == firstDay).Occupancy).Should().Be((1, 0));
        SeatsOf(storedSession.Occurrences.Single(day => day.Id == secondDay).Occupancy).Should().Be((0, 1));
    }

    /// <summary>Persist both names and reject a history in which a seat never changed.</summary>
    [Fact]
    public async Task SeatChanges_KeepNamesAndRejectAnUnchangedSeat()
    {
        var (session, day, _) = await APublishedSessionOverTwoDaysAsync();
        var enrollment = await EnrollAsync(session, UserId.Generate(), seat: DeliveryChoice.Remote);
        await ChangeSeatAsync(session, enrollment.Id, day, DeliveryChoice.Onsite, Moments.Now.AddDays(1));

        await using var read = _store.OpenSession();
        var json = await read.Database.SqlQueryRaw<string>("SELECT SeatChanges AS Value FROM Enrollment").SingleAsync();
        using var document = System.Text.Json.JsonDocument.Parse(json);
        var change = document.RootElement[0];
        change.GetProperty("PreviousSeat").GetString().Should().Be("Remote");
        change.GetProperty("NewSeat").GetString().Should().Be("Onsite");

        await _store.ExecuteAsync($"UPDATE Enrollment SET SeatChanges = {json.Replace("Onsite", "Remote", StringComparison.Ordinal)}");
        var load = () => ReadAsync(repository => repository.GetByIdAsync(enrollment.Id));
        await load.Should().ThrowAsync<InvalidOperationException>().WithMessage("*SeatChanges*");
    }

    /// <summary>
    /// A later change is written after the earlier ones: the list an enrollment keeps for its whole
    /// life grew, and the tracker saw it.
    /// </summary>
    [Fact]
    public async Task ALaterChangeOfSeat_IsWrittenAfterTheEarlierOnes()
    {
        var (session, firstDay, secondDay) = await APublishedSessionOverTwoDaysAsync();
        var enrollment = await EnrollAsync(session, UserId.Create(Guid.NewGuid()));

        await ChangeSeatAsync(session, enrollment.Id, firstDay, DeliveryChoice.Remote, Moments.Now.AddDays(1));
        await ChangeSeatAsync(session, enrollment.Id, secondDay, DeliveryChoice.Remote, Moments.Now.AddDays(2));
        await ChangeSeatAsync(session, enrollment.Id, firstDay, DeliveryChoice.Onsite, Moments.Now.AddDays(3));

        var stored = (await ReadAsync(repository => repository.GetByIdAsync(enrollment.Id)))!;
        stored.SeatChanges.Select(change => (change.TrainingOccurrenceId, change.NewSeat)).Should().Equal(
            (firstDay, DeliveryChoice.Remote),
            (secondDay, DeliveryChoice.Remote),
            (firstDay, DeliveryChoice.Onsite));
        var storedSession = await ReadSessionAsync(session);
        SeatsOf(storedSession.Occurrences.Single(day => day.Id == firstDay).Occupancy).Should().Be((1, 0));
        SeatsOf(storedSession.Occurrences.Single(day => day.Id == secondDay).Occupancy).Should().Be((0, 1));
    }

    /// <summary>
    /// A participant who withdraws after a change gives back the seat held on each day, and what
    /// they changed stays written.
    /// </summary>
    [Fact]
    public async Task AWithdrawalAfterAChangeOfSeat_EmptiesEachDayOfTheSeatHeldInIt()
    {
        var (session, firstDay, _) = await APublishedSessionOverTwoDaysAsync();
        var enrollment = await EnrollAsync(session, UserId.Create(Guid.NewGuid()));
        await ChangeSeatAsync(session, enrollment.Id, firstDay, DeliveryChoice.Remote, Moments.Now);

        await WithdrawAsync(session, enrollment.Id);

        var storedSession = await ReadSessionAsync(session);
        storedSession.Occupancy.Should().Be(SeatOccupancy.Empty);
        storedSession.Occurrences.Should().OnlyContain(day => day.Occupancy == OccurrenceOccupancy.Empty);
        (await ReadAsync(repository => repository.GetByIdAsync(enrollment.Id)))!.SeatChanges.Should().ContainSingle();
    }

    /// <summary>
    /// The named questions answer the enrollments that hold a seat, and the member's list answers
    /// every one of theirs.
    /// </summary>
    [Fact]
    public async Task TheNamedQuestions_TellAHeldSeatFromAWithdrawnOne()
    {
        var session = await APublishedSessionAsync();
        var participant = UserId.Create(Guid.NewGuid());
        var withdrawn = await EnrollAsync(session, participant);
        await WithdrawAsync(session, withdrawn.Id);
        var held = await EnrollAsync(session, participant);

        (await ReadAsync(repository => repository.HoldsASeatAsync(session, participant))).Should().BeTrue();
        (await ReadAsync(repository => repository.GetConfirmedByParticipantAsync(participant)))
            .Select(enrollment => enrollment.Id).Should().Equal(held.Id);
        (await ReadAsync(repository => repository.GetParticipantPageBySessionAsync(session, new PageRequest(), Moments.Now)))
            .Items.Select(enrollment => enrollment.Id).Should().Equal(held.Id);
        (await ReadAsync(repository => repository.GetPageByParticipantAsync(participant, new PageRequest(), Moments.Now)))
            .TotalCount.Should().Be(2);
    }

    /// <summary>
    /// The filtered index refuses a second enrollment holding a seat for the same member and
    /// session, which is what settles two requests racing past the question.
    /// </summary>
    [Fact]
    public async Task ASecondSeatForTheSameMember_IsRefusedByTheDatabase()
    {
        var session = await APublishedSessionAsync();
        var participant = UserId.Create(Guid.NewGuid());
        await EnrollAsync(session, participant);

        var second = async () => await EnrollAsync(session, participant, askFirst: false);

        await second.Should().ThrowAsync<DbUpdateException>();
    }

    private async Task<TrainingSessionId> APublishedSessionAsync()
        => (await StoreAsync(Sessions.Published())).Id;

    private async Task<(TrainingSessionId Session, TrainingOccurrenceId FirstDay, TrainingOccurrenceId SecondDay)>
        APublishedSessionOverTwoDaysAsync()
    {
        var session = await StoreAsync(Sessions.PublishedOverTwoDays());
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).Select(day => day.Id).ToArray();

        return (session.Id, days[0], days[1]);
    }

    private async Task<TrainingSession> StoreAsync(PlannedSession planned)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(planned.Calendar);
        new TrainingSessionRepository(context).Add(planned.Session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return planned.Session;
    }

    private async Task<TrainingSession> ReadSessionAsync(TrainingSessionId sessionId)
    {
        await using var context = _store.OpenSession();

        return (await new TrainingSessionRepository(context).GetPublishedAsync(sessionId))!;
    }

    private static (int Onsite, int Remote) SeatsOf(OccurrenceOccupancy occupancy) => (occupancy.Onsite, occupancy.Remote);

    private async Task ChangeSeatAsync(
        TrainingSessionId sessionId,
        EnrollmentId enrollmentId,
        TrainingOccurrenceId day,
        DeliveryChoice seat,
        DateTimeOffset now)
    {
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var enrollments = new EnrollmentRepository(context);
        var session = (await sessions.GetPublishedAsync(sessionId))!;
        var enrollment = (await enrollments.GetByIdAsync(enrollmentId))!;

        EnrollmentDomainService.ChangeSeat(session, enrollment, day, seat, now).ShouldBeSuccess();
        sessions.Update(session);
        enrollments.Update(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    // The production path, in one session: the session and the domain service decide, and both
    // aggregates are saved together. Not asking first plays the request that loses the race.
    private async Task<Enrollment> EnrollAsync(
        TrainingSessionId sessionId,
        UserId participant,
        bool askFirst = true,
        DeliveryChoice? seat = null,
        AgreedTitle? agreedTitle = null,
        StatedPrerequisites? prerequisites = null)
    {
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var enrollments = new EnrollmentRepository(context);
        var session = (await sessions.GetPublishedAsync(sessionId))!;

        var enrollment = (await EnrollmentDomainService.EnrollAsync(
            session,
            EnrollmentId.Generate(),
            participant,
            null,
            seat ?? DeliveryChoice.Onsite,
            new ParticipantVerifications(),
            askFirst ? enrollments : new EnrollmentQuestions(),
            Moments.Now,
            agreedTitle: agreedTitle,
            prerequisites: prerequisites,
            confirmedPrerequisites: prerequisites?.Reference)).ShouldBeSuccess();
        sessions.Update(session);
        enrollments.Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return enrollment;
    }

    private async Task WithdrawAsync(TrainingSessionId sessionId, EnrollmentId enrollmentId)
    {
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var enrollments = new EnrollmentRepository(context);
        var session = (await sessions.GetPublishedAsync(sessionId))!;
        var enrollment = (await enrollments.GetByIdAsync(enrollmentId))!;

        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();
        sessions.Update(session);
        enrollments.Update(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<T> ReadAsync<T>(Func<EnrollmentRepository, Task<T>> question)
    {
        await using var context = _store.OpenSession();

        return await question(new EnrollmentRepository(context));
    }
}
