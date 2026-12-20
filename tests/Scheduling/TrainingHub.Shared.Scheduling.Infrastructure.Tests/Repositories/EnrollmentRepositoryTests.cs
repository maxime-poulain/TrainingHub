using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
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

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// An enrollment comes back as it was written: its session, participant, seat, the price it
    /// agreed to and when.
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
        stored.SeatChanges.Should().BeEmpty();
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
        SeatsOf(storedSession.Occupancy).Should().Be((0, 1));
        SeatsOf(storedSession.Occurrences.Single(day => day.Id == firstDay).Occupancy).Should().Be((1, 0));
        SeatsOf(storedSession.Occurrences.Single(day => day.Id == secondDay).Occupancy).Should().Be((0, 1));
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
        storedSession.Occurrences.Should().OnlyContain(day => day.Occupancy == SeatOccupancy.Empty);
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

    private static (int Onsite, int Remote) SeatsOf(SeatOccupancy occupancy) => (occupancy.Onsite, occupancy.Remote);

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
        DeliveryChoice? seat = null)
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
            Moments.Now)).ShouldBeSuccess();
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
