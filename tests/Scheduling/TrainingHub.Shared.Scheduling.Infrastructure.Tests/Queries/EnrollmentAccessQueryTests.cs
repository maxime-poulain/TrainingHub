using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>
/// How an enrollment's holder gets in, read through the real model for the confirmation they are
/// mailed: the part of their seat, and nothing once they no longer take part (ADR 0138).
/// </summary>
public sealed class EnrollmentAccessQueryTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A remote seat in a hybrid session reads the remote room; a seat on site reads the place; a
    /// withdrawn enrollment and an unknown one read nothing.
    /// </summary>
    [Fact]
    public async Task EachEnrollment_ReadsTheAccessOfItsOwnSeat()
    {
        var (session, calendar) = Sessions.Published(Deliveries.Hybrid());
        var remote = Enroll(session, DeliveryChoice.Remote);
        var onsite = Enroll(session, DeliveryChoice.Onsite);
        var withdrawn = Enroll(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now).ShouldBeSuccess();
        await using (var context = _store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            var enrollments = new EnrollmentRepository(context);
            enrollments.Add(remote);
            enrollments.Add(onsite);
            enrollments.Add(withdrawn);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var reading = _store.OpenSession();
        var query = new EnrollmentAccessQuery(reading);

        var remoteAccess = await query.GetByEnrollmentIdAsync(remote.Id.Value);
        remoteAccess!.RemoteUrl.Should().Be("https://meet.example.com/room-1");
        remoteAccess.Street.Should().BeNull();
        (await query.GetByEnrollmentIdAsync(onsite.Id.Value))!.Street.Should().Be("Rue de la Loi 16");
        (await query.GetByEnrollmentIdAsync(withdrawn.Id.Value)).Should().BeNull();
        (await query.GetByEnrollmentIdAsync(Guid.NewGuid())).Should().BeNull();
    }

    private static Enrollment Enroll(Domain.Aggregates.TrainingSessionAggregate.TrainingSession session, DeliveryChoice seat)
        => EnrollmentDomainService.EnrollAsync(
                session,
                EnrollmentId.Generate(),
                UserId.Create(Guid.NewGuid()),
                null,
                seat,
                new ParticipantVerifications(),
                new EnrollmentQuestions(),
                Moments.Now)
            .GetAwaiter().GetResult()
            .ShouldBeSuccess();
}
