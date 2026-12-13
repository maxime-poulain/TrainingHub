using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for publishing and canceling a <c>TrainingSession</c>.
/// </summary>
public sealed class TrainingSessionPublicationTests
{
    /// <summary>
    /// Publish, a complete draft, publishes the session.
    /// </summary>
    [Fact]
    public void Publish_ACompleteDraft_PublishesTheSession()
    {
        var session = Sessions.ReadyDraft();

        session.Publish(Moments.Now).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// Publish, an empty draft, reports everything that is missing at once.
    /// </summary>
    [Fact]
    public void Publish_AnEmptyDraft_ReportsEverythingThatIsMissingAtOnce()
    {
        var session = Sessions.Draft();

        var errors = session.Publish(Moments.Now).ShouldBeFailure();

        errors.Select(error => error.ErrorCode).Should().BeEquivalentTo(
        [
            TrainingSessionErrorCodes.NoOccurrence,
            TrainingSessionErrorCodes.NoDelivery,
            TrainingSessionErrorCodes.NoEnrollmentPeriod,
        ]);
        session.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>
    /// Publish, an occurrence that has started since it was written, is refused.
    /// </summary>
    [Fact]
    public void Publish_AnOccurrenceThatHasStartedSinceItWasWritten_IsRefused()
    {
        var session = Sessions.ReadyDraft();

        session.Publish(Moments.Now.AddDays(30))
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceInThePast);
    }

    /// <summary>
    /// Publish, an enrollment period still open when the first occurrence starts, is refused.
    /// </summary>
    [Fact]
    public void Publish_AnEnrollmentPeriodStillOpenWhenTheFirstOccurrenceStarts_IsRefused()
    {
        var session = Sessions.ReadyDraft();
        session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now, Moments.Now.AddDays(31)).ShouldBeSuccess())
            .ShouldBeSuccess();

        session.Publish(Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence);
    }

    /// <summary>
    /// Publish, an enrollment period closing as the first occurrence starts, is accepted.
    /// </summary>
    [Fact]
    public void Publish_AnEnrollmentPeriodClosingAsTheFirstOccurrenceStarts_IsAccepted()
    {
        var session = Sessions.ReadyDraft();
        session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now, Moments.Now.AddDays(30)).ShouldBeSuccess())
            .ShouldBeSuccess();

        session.Publish(Moments.Now).ShouldBeSuccess();
    }

    /// <summary>
    /// Publish, a session already published, is refused.
    /// </summary>
    [Fact]
    public void Publish_ASessionAlreadyPublished_IsRefused()
    {
        var session = Sessions.Published();

        session.Publish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.NotDraft);
    }

    /// <summary>
    /// A published session nobody enrolled in, still changes by an ordinary edit.
    /// </summary>
    [Fact]
    public void APublishedSessionNobodyEnrolledIn_StillChangesByAnOrdinaryEdit()
    {
        var session = Sessions.Published();
        var schedule = Moments.ScheduleIn(days: 35);

        session.ChangeOccurrenceSchedule(session.OnlyOccurrenceId(), schedule, Moments.Now).ShouldBeSuccess();
        session.ScheduleOccurrence(TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 36), Moments.Now).ShouldBeSuccess();
        session.ChangeDelivery(Deliveries.Remote()).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now, Moments.Now.AddDays(10)).ShouldBeSuccess())
            .ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(3).ShouldBeSuccess()).ShouldBeSuccess();

        session.Occurrences.Should().HaveCount(2);
        session.Occurrences.Should().OnlyContain(occurrence => occurrence.Reschedules.Count == 0);
    }

    /// <summary>
    /// A published session, keeps what publication asked for.
    /// </summary>
    /// <remarks>
    /// The edits stay free, the invariants do not lapse: the last occurrence cannot go, and no
    /// occurrence or enrollment period may leave enrollment open past the first start.
    /// </remarks>
    [Fact]
    public void APublishedSession_KeepsWhatPublicationAskedFor()
    {
        var session = Sessions.Published();

        session.RemoveOccurrence(session.OnlyOccurrenceId())
            .ShouldContainError(TrainingSessionErrorCodes.NoOccurrence);
        session.ScheduleOccurrence(TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence);
        session.ChangeOccurrenceSchedule(session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence);
        session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now, Moments.Now.AddDays(31)).ShouldBeSuccess())
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence);

        session.Occurrences.Should().ContainSingle();
    }

    /// <summary>
    /// Cancel, a published session, cancels it and keeps its seats.
    /// </summary>
    [Fact]
    public void Cancel_APublishedSession_CancelsItAndKeepsItsSeats()
    {
        var session = Sessions.WithAnEnrollment();

        session.Cancel().ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1);
    }

    /// <summary>
    /// Cancel, a draft, is refused.
    /// </summary>
    [Fact]
    public void Cancel_ADraft_IsRefused()
    {
        var session = Sessions.ReadyDraft();

        session.Cancel().ShouldContainError(TrainingSessionErrorCodes.NotPublished);

        session.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>
    /// A canceled session, refuses every change.
    /// </summary>
    [Fact]
    public void ACanceledSession_RefusesEveryChange()
    {
        var session = Sessions.Published();
        var occurrenceId = session.OnlyOccurrenceId();
        session.Cancel().ShouldBeSuccess();

        Result[] refusals =
        [
            session.Cancel(),
            session.Publish(Moments.Now),
            session.ScheduleOccurrence(TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 40), Moments.Now),
            session.ChangeOccurrenceSchedule(occurrenceId, Moments.ScheduleIn(days: 40), Moments.Now),
            session.RemoveOccurrence(occurrenceId),
            session.RescheduleOccurrence(
                occurrenceId, Moments.ScheduleIn(days: 40), RescheduleReason.Planned, UserId.Generate(), Moments.Now),
            session.ChangeDelivery(Deliveries.Remote()),
            session.ChangeEnrollmentPeriod(Moments.OpenEnrollment()),
            session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()),
            session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now),
        ];

        foreach (var refusal in refusals)
        {
            refusal.ShouldContainError(TrainingSessionErrorCodes.Canceled);
        }

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
    }
}
