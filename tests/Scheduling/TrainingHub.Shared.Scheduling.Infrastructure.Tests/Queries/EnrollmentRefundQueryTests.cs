using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>Reads the refund a refusal owes through the stored model (FIN-23).</summary>
public sealed class EnrollmentRefundQueryTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A refused enrollment answers its agreed price including VAT, zero for a free session. A seat
    /// still held and an unknown enrollment answer no amount, and nothing is tracked.
    /// </summary>
    [Theory]
    [InlineData(450, 544.50)]
    [InlineData(0, 0)]
    public async Task ARefusal_AnswersTheAgreedPriceIncludingVat_AndNoOtherSeatDoes(decimal excludingVat, decimal owed)
    {
        var session = PublishedSessions.Planned(TrainerCalendar.OpenFor(TrainerId.Generate()), days: 30);
        session.ChangePrice(Price.Create(excludingVat, 21).ShouldBeSuccess()).ShouldBeSuccess();
        var refused = PublishedSessions.Enroll(session, UserId.Generate());
        var confirmed = PublishedSessions.Enroll(session, UserId.Generate());
        var motive = ConductMotive.Create("ArrivesLate", null).ShouldBeSuccess();
        EnrollmentDomainService.Refuse(session, refused, motive, Moments.Now.AddDays(1)).ShouldBeSuccess();
        await using (var setup = _store.OpenSession())
        {
            new TrainingSessionRepository(setup).Add(session);
            var enrollments = new EnrollmentRepository(setup);
            enrollments.Add(refused);
            enrollments.Add(confirmed);
            await new SchedulingUnitOfWork(setup).SaveChangesAsync();
        }

        await using var context = _store.OpenSession();
        var query = new EnrollmentRefundQuery(context);

        (await query.GetRefusalRefundDueAsync(refused.Id.Value)).Should().Be(owed);
        (await query.GetRefusalRefundDueAsync(confirmed.Id.Value)).Should().BeNull();
        (await query.GetRefusalRefundDueAsync(Guid.CreateVersion7())).Should().BeNull();
        context.ChangeTracker.Entries().Should().BeEmpty();
    }
}
