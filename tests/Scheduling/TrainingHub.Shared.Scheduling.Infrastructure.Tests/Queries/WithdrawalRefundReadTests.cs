using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>FIN-26 to FIN-28. What a withdrawal settled is stored with it, and is what the member's email reads.</summary>
public sealed class WithdrawalRefundReadTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>The refund is read back as the withdrawal settled it, by the deadline or just after it.</summary>
    /// <param name="ticksFromTheDeadline">When the participant withdraws, counted from the refund deadline.</param>
    /// <param name="refunded">Whether they are owed the agreed price.</param>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task AWithdrawal_KeepsWhatItSettled(long ticksFromTheDeadline, bool refunded)
    {
        var id = await StoreAsync(withdrawnAt: Moments.Now.AddDays(23).AddTicks(ticksFromTheDeadline));

        var stored = await ReadAsync(id);
        stored.WithdrawnWithRefund.Should().Be(refunded);
        stored.RefundLostByTransfer.Should().BeFalse();
        stored.WithdrawalRefundDue.Should().Be(refunded ? Prices.Standard : null);
        (await FindAsync(id)).Should().Be(new EnrollmentRefundDto(refunded ? 544.50m : null, null, false));
    }

    /// <summary>A seat still held and a free session leave nothing to say of a refund, nor does an unknown enrollment.</summary>
    [Fact]
    public async Task NoWithdrawalToRefund_AnswersNothing()
    {
        var held = await StoreAsync(withdrawnAt: null);
        var free = await StoreAsync(withdrawnAt: Moments.Now, Price.Create(0m, 0).ShouldBeSuccess());

        (await FindAsync(held)).Should().BeNull();
        (await FindAsync(free)).Should().BeNull();
        (await FindAsync(Guid.CreateVersion7())).Should().BeNull();
    }

    /// <summary>A transfer is no withdrawal to refund, and what it costs is stored with the seat it gave.</summary>
    [Fact]
    public async Task ATransferMadeTooLate_IsStoredWithTheSeatItGave()
    {
        var (left, held) = await PublishedSessions.TransferredTooLateAsync(_store, UserId.Generate());

        (await ReadAsync(left)).RefundLostByTransfer.Should().BeFalse();
        (await ReadAsync(held)).RefundLostByTransfer.Should().BeTrue();
        (await FindAsync(left)).Should().BeNull();
    }

    private async Task<Guid> StoreAsync(DateTimeOffset? withdrawnAt, Price? price = null)
    {
        var (session, calendar) = Sessions.ReadyDraft();
        session.ChangePrice(price ?? Prices.Standard).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        if (withdrawnAt is { } now)
        {
            EnrollmentDomainService.Withdraw(session, enrollment, now).ShouldBeSuccess();
        }

        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return enrollment.Id.Value;
    }

    private async Task<Enrollment> ReadAsync(Guid id)
    {
        await using var context = _store.OpenSession();
        return (await new EnrollmentRepository(context).GetByIdAsync(EnrollmentId.Create(id)))!;
    }

    private async Task<EnrollmentRefundDto?> FindAsync(Guid id)
    {
        await using var context = _store.OpenSession();
        return await new EnrollmentRefundQuery(context).FindOnWithdrawalAsync(id);
    }
}
