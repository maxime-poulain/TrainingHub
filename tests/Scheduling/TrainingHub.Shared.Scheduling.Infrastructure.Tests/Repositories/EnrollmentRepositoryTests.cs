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
        (await ReadAsync(repository => repository.GetActiveByParticipantAsync(participant)))
            .Select(enrollment => enrollment.Id).Should().Equal(held.Id);
        (await ReadAsync(repository => repository.GetParticipantPageBySessionAsync(session, new PageRequest())))
            .Items.Select(enrollment => enrollment.Id).Should().Equal(held.Id);
        (await ReadAsync(repository => repository.GetPageByParticipantAsync(participant, new PageRequest())))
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
    {
        var planned = Sessions.Published();
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(planned.Calendar);
        new TrainingSessionRepository(context).Add(planned.Session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return planned.Session.Id;
    }

    // The production path, in one session: the session and the domain service decide, and both
    // aggregates are saved together. Not asking first plays the request that loses the race.
    private async Task<Enrollment> EnrollAsync(TrainingSessionId sessionId, UserId participant, bool askFirst = true)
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
            DeliveryChoice.Onsite,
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
