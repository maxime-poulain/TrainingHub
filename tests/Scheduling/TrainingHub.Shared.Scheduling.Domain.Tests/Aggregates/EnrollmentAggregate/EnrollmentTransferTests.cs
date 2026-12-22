using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>ENR-62. A participant exchanges a whole enrollment at the agreed price.</summary>
public sealed class EnrollmentTransferTests
{
    /// <summary>A release offers the seat once. A replay neither releases nor announces anything.</summary>
    [Fact]
    public async Task Transfer_GivesTheSeatToTheWaitingListAndKeepsBothHistories()
    {
        var source = Sessions.Published(Deliveries.Onsite(2)).Session;
        var original = await EnrollAsync(source);
        await EnrollAsync(source);
        original.ChangeAbsence(source, source.OnlyOccurrenceId(), original.Participant, true, Moments.Now)
            .ShouldBeSuccess();
        var waiting = UserId.Generate();
        (await EnrollmentDomainService.JoinWaitingListAsync(source, waiting, null, new ParticipantVerifications(),
            new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        var destination = Alternative(source);
        original.ClearDomainEvents();

        var replacement = (await TransferAsync(source, original, destination)).ShouldBeSuccess();
        (await TransferAsync(source, original, destination)).ShouldContainError(EnrollmentErrorCodes.NotActive);

        original.Status.Should().Be(EnrollmentStatus.Withdrawn);
        original.WithdrawnAt.Should().Be(replacement.EnrolledAt);
        replacement.Id.Should().NotBe(original.Id);
        original.AbsenceReports.Should().ContainSingle();
        replacement.AbsenceReports.Should().BeEmpty();
        replacement.Status.Should().Be(EnrollmentStatus.Confirmed);
        original.OutgoingTransferId.Should().NotBeNull().And.Be(replacement.IncomingTransferId!);
        original.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<ParticipantWithdrewDomainEvent>();
        replacement.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<ParticipantEnrolledDomainEvent>();
        source.DomainEvents.OfType<SeatOfferedDomainEvent>().Should().ContainSingle().Which.Member.Should().Be(waiting);
        source.Occupancy.Total.Should().Be(1);
        destination.Occupancy.Total.Should().Be(1);
    }

    /// <summary>A second transfer preserves both links until the original enrollment is unlinked.</summary>
    [Fact]
    public async Task Transfer_ChainsEpisodesWithoutKeepingTheParticipantAfterExpiry()
    {
        var first = Sessions.Published().Session;
        var second = Alternative(first);
        var third = Alternative(first);
        var original = await EnrollAsync(first);
        var next = (await TransferAsync(first, original, second)).ShouldBeSuccess();
        var last = (await TransferAsync(second, next, third)).ShouldBeSuccess();

        next.IncomingTransferId.Should().Be(original.OutgoingTransferId!);
        next.OutgoingTransferId.Should().Be(last.IncomingTransferId!);
        next.IncomingTransferId.Should().NotBe(next.OutgoingTransferId!);
        next.UnlinkExpiredParticipant(Moments.Now, Moments.Now.AddYears(3)).ShouldBeSuccess();
        next.IncomingTransferId.Should().BeNull();
        next.OutgoingTransferId.Should().BeNull();
    }

    /// <summary>The participant keeps the original seat and no confirmation is raised on refusal.</summary>
    [Fact]
    public async Task Transfer_RequiresOpenGroupsOfTheSameTrainingAndTheSamePrice()
    {
        var source = Sessions.Published().Session;
        var original = await EnrollAsync(source);
        original.ClearDomainEvents();
        var destination = Alternative(source);
        var differentPrice = Alternative(source, Price.Create(451m, 21).ShouldBeSuccess());
        foreach (var other in new[] { source, Sessions.Published().Session, differentPrice })
        {
            (await TransferAsync(source, original, other)).ShouldContainError(EnrollmentErrorCodes.InvalidTransfer);
        }

        (await TransferAsync(source, original, destination, source.EnrollmentPeriod!.ClosesAt))
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosed);
        (await TransferAsync(source, original, destination, source.Occurrences.Single().Schedule.StartsAt))
            .ShouldContainError(EnrollmentErrorCodes.InvalidTransfer);
        (await TransferAsync(source, original, destination, conflict: true))
            .ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        (await TransferAsync(source, original, destination, verified: false))
            .ShouldContainError(EnrollmentErrorCodes.UnverifiedParticipant);

        original.Status.Should().Be(EnrollmentStatus.Confirmed);
        original.OutgoingTransferId.Should().BeNull();
        original.DomainEvents.Should().BeEmpty();
        source.Occupancy.Total.Should().Be(1);
        destination.Occupancy.Total.Should().Be(0);
        differentPrice.Occupancy.Total.Should().Be(0);
    }

    /// <summary>A reserved seat stays reserved even if the transfer races with the offer.</summary>
    [Fact]
    public async Task Transfer_CannotConsumeAWaitingListReservation()
    {
        var source = Sessions.Published().Session;
        var original = await EnrollAsync(source);
        var destination = Alternative(source);
        var leaving = await EnrollAsync(destination);
        await EnrollAsync(destination);
        var waiting = UserId.Generate();
        (await EnrollmentDomainService.JoinWaitingListAsync(destination, waiting, null, new ParticipantVerifications(),
            new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(destination, leaving, Moments.Now).ShouldBeSuccess();

        (await TransferAsync(source, original, destination)).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        destination.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(waiting);
        original.Status.Should().Be(EnrollmentStatus.Confirmed);
        source.Occupancy.Total.Should().Be(1);
        destination.Occupancy.Total.Should().Be(1);
    }

    private static TrainingSession Alternative(TrainingSession source, Price? price = null)
    {
        var (session, calendar) = Sessions.ReadyDraft(Deliveries.Onsite(2), source.TrainingId);
        if (price is not null)
        {
            session.ChangePrice(price).ShouldBeSuccess();
        }

        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        return session;
    }

    private static async Task<Enrollment> EnrollAsync(TrainingSession session)
        => (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(), null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();

    private static Task<Result<Enrollment>> TransferAsync(
        TrainingSession source, Enrollment original, TrainingSession destination, DateTimeOffset? now = null,
        bool conflict = false, bool verified = true)
        => EnrollmentDomainService.EnrollAsync(destination, EnrollmentId.Generate(), original.Participant, null,
            DeliveryChoice.Onsite, new ParticipantVerifications(verified), new EnrollmentQuestions(), now ?? Moments.Now,
            commitments: conflict ? [destination.Occurrences.Single().Schedule] : [],
            transferFrom: (source, original));
}
