using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for publishing, unpublishing and canceling a <c>TrainingSession</c>.
/// </summary>
public sealed class TrainingSessionPublicationTests
{
    /// <summary>
    /// Publish, a complete draft, publishes the session.
    /// </summary>
    [Fact]
    public void Publish_ACompleteDraft_PublishesTheSession()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// Publish, an empty draft of a training no longer on offer, reports everything that is
    /// missing at once, the training included.
    /// </summary>
    [Fact]
    public async Task Publish_AnEmptyDraftOfATrainingNotOnOffer_ReportsEverythingThatIsMissingAtOnce()
    {
        var (session, calendar) = Sessions.Draft();

        var errors = (await TrainingSessionPlanningDomainService.PublishAsync(session, calendar, Offers.NotOnOffer, Moments.Now)).ShouldBeFailure();

        errors.Select(error => error.ErrorCode).Should().BeEquivalentTo(
        [
            TrainingSessionErrorCodes.NoOccurrence,
            TrainingSessionErrorCodes.NoDelivery,
            TrainingSessionErrorCodes.NoEnrollmentPeriod,
            TrainingSessionErrorCodes.NoMinimumParticipants,
            TrainingSessionErrorCodes.NoPrice,
            TrainingSessionErrorCodes.TrainingNotOnOffer,
        ]);
        session.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>
    /// Publish, a complete draft of a training that is not on offer, is refused and stays a draft.
    /// </summary>
    [Fact]
    public async Task Publish_ACompleteDraftOfATrainingNotOnOffer_IsRefused()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        (await TrainingSessionPlanningDomainService.PublishAsync(session, calendar, Offers.NotOnOffer, Moments.Now))
            .ShouldContainError(TrainingSessionErrorCodes.TrainingNotOnOffer);

        session.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>
    /// Publish asks about the session's own training, and about nothing else.
    /// </summary>
    [Fact]
    public async Task Publish_AsksAboutTheSessionsOwnTraining()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        var asked = new List<TrainingId>();

        (await TrainingSessionPlanningDomainService.PublishAsync(session, calendar, new RecordingOffer(asked), Moments.Now)).ShouldBeSuccess();

        asked.Should().Equal(session.TrainingId);
    }

    /// <summary>
    /// Publish, a draft that says nothing of its minimum of participants, is refused.
    /// </summary>
    [Fact]
    public void Publish_ADraftWithoutAMinimumOfParticipants_IsRefused()
    {
        var (session, calendar) = Sessions.Draft();
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 30), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();

        var errors = session.PublishOnOffer(calendar, Moments.Now).ShouldBeFailure();

        errors.Select(error => error.ErrorCode).Should().Equal(TrainingSessionErrorCodes.NoMinimumParticipants);
    }

    /// <summary>
    /// Publish, an occurrence that has started since it was written, is refused.
    /// </summary>
    [Fact]
    public void Publish_AnOccurrenceThatHasStartedSinceItWasWritten_IsRefused()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        session.PublishOnOffer(calendar, Moments.Now.AddDays(30))
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceInThePast);
    }

    /// <summary>
    /// Publish, an enrollment period still open when the first occurrence starts, is refused.
    /// </summary>
    [Fact]
    public void Publish_AnEnrollmentPeriodStillOpenWhenTheFirstOccurrenceStarts_IsRefused()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now, Moments.Now.AddDays(31)).ShouldBeSuccess(), Moments.Now)
            .ShouldBeSuccess();

        session.PublishOnOffer(calendar, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence);
    }

    /// <summary>
    /// Publish, an enrollment period closing as the first occurrence starts, is accepted.
    /// </summary>
    [Fact]
    public void Publish_AnEnrollmentPeriodClosingAsTheFirstOccurrenceStarts_IsAccepted()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now, Moments.Now.AddDays(30)).ShouldBeSuccess(), Moments.Now)
            .ShouldBeSuccess();

        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
    }

    /// <summary>
    /// Publish, an enrollment period that has already closed, is refused and stays a draft: a
    /// session nobody can join would only wait to be canceled below its minimum.
    /// </summary>
    [Fact]
    public void Publish_AnEnrollmentPeriodThatHasAlreadyClosed_IsRefused()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        session.ChangeEnrollmentPeriod(
                EnrollmentPeriod.Create(Moments.Now.AddDays(-7), Moments.Now.AddDays(-1)).ShouldBeSuccess(), Moments.Now)
            .ShouldBeSuccess();

        session.PublishOnOffer(calendar, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentAlreadyClosed);

        session.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>
    /// Publish, an enrollment period closing at the very instant of publication, is refused:
    /// enrollment is closed from that instant on.
    /// </summary>
    [Fact]
    public void Publish_AnEnrollmentPeriodClosingAtTheInstantOfPublication_IsRefused()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        session.ChangeEnrollmentPeriod(
                EnrollmentPeriod.Create(Moments.Now.AddDays(-7), Moments.Now.AddDays(10)).ShouldBeSuccess(), Moments.Now)
            .ShouldBeSuccess();

        session.PublishOnOffer(calendar, Moments.Now.AddDays(10))
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentAlreadyClosed);
    }

    /// <summary>
    /// Publish, an enrollment period that opened in the past and closes later, is accepted, and
    /// the session takes enrollments from the moment it is published.
    /// </summary>
    [Fact]
    public void Publish_AnEnrollmentPeriodThatOpenedInThePast_OpensEnrollmentAtOnce()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        session.ChangeEnrollmentPeriod(
                EnrollmentPeriod.Create(Moments.Now.AddDays(-7), Moments.Now.AddTicks(1)).ShouldBeSuccess(), Moments.Now)
            .ShouldBeSuccess();

        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();

        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
    }

    /// <summary>
    /// ChangeEnrollmentPeriod, a period that has already closed, is accepted on a draft, which is
    /// offered to nobody, and refused on a published session, which would then be offered to
    /// nobody either.
    /// </summary>
    [Fact]
    public void ChangeEnrollmentPeriod_APeriodThatHasAlreadyClosed_IsRefusedOnlyOnceTheSessionIsPublished()
    {
        var closed = EnrollmentPeriod.Create(Moments.Now.AddDays(-7), Moments.Now).ShouldBeSuccess();
        var (draft, _) = Sessions.ReadyDraft();
        var (published, _) = Sessions.Published();
        var before = published.EnrollmentPeriod;

        draft.ChangeEnrollmentPeriod(closed, Moments.Now).ShouldBeSuccess();
        published.ChangeEnrollmentPeriod(closed, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentAlreadyClosed);

        published.EnrollmentPeriod.Should().Be(before);
    }

    /// <summary>
    /// Publish, a session already published, is refused.
    /// </summary>
    [Fact]
    public void Publish_ASessionAlreadyPublished_IsRefused()
    {
        var (session, calendar) = Sessions.Published();

        session.PublishOnOffer(calendar, Moments.Now).ShouldContainError(TrainingSessionErrorCodes.NotDraft);
    }

    /// <summary>
    /// A published session nobody enrolled in, still changes by an ordinary edit.
    /// </summary>
    [Fact]
    public void APublishedSessionNobodyEnrolledIn_StillChangesByAnOrdinaryEdit()
    {
        var (session, calendar) = Sessions.Published();
        var schedule = Moments.ScheduleIn(days: 35);

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, session.OnlyOccurrenceId(), schedule, Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 36), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Remote(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now, Moments.Now.AddDays(10)).ShouldBeSuccess(), Moments.Now)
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
        var (session, calendar) = Sessions.Published();

        TrainingSessionPlanningDomainService.RemoveOccurrence(session, calendar, session.OnlyOccurrenceId(), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.NoOccurrence);
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence);
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence);
        session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now, Moments.Now.AddDays(31)).ShouldBeSuccess(), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence);

        session.Occurrences.Should().ContainSingle();
    }

    /// <summary>
    /// Unpublish, a published session nobody enrolled in, takes it back to a draft that keeps
    /// everything it said, and the hours it holds in its trainer's calendar.
    /// </summary>
    [Fact]
    public void Unpublish_APublishedSessionNobodyEnrolledIn_TakesItBackToADraftThatKeepsItsSlot()
    {
        var (session, calendar) = Sessions.Published();
        var occurrence = session.Occurrences.Single();

        session.Unpublish(Moments.Now).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Draft);
        session.Occurrences.Should().ContainSingle().Which.Should().Be(occurrence);
        session.Delivery.Should().NotBeNull();
        session.EnrollmentPeriod.Should().NotBeNull();
        session.MinimumParticipants.Should().NotBeNull();
        calendar.Commitments.Should().ContainSingle()
            .Which.TrainingOccurrenceId.Should().Be(occurrence.Id);
    }

    /// <summary>
    /// An unpublished session, is published again.
    /// </summary>
    [Fact]
    public void AnUnpublishedSession_IsPublishedAgain()
    {
        var (session, calendar) = Sessions.Published();
        session.Unpublish(Moments.Now).ShouldBeSuccess();

        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// Unpublish, a session somebody is enrolled in, is refused.
    /// </summary>
    [Fact]
    public void Unpublish_ASessionSomebodyIsEnrolledIn_IsRefused()
    {
        var (session, _) = Sessions.WithAnEnrollment();

        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.HasParticipants);

        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// A withdrawal frees the seat but preserves the session and its schedule.
    /// </summary>
    [Fact]
    public void Unpublish_AfterTheLastWithdrawal_IsRefused()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        session.ReleaseSeat(DeliveryChoice.Onsite, [], Moments.Now).ShouldBeSuccess();

        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.EnrollmentHasBegun);

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.DomainEvents.Should().BeEmpty();
        calendar.Commitments.Should().ContainSingle();
        session.HasEverHadAnEnrollment.Should().BeTrue();
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 35), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.ScheduleFrozen);
    }

    /// <summary>
    /// Unpublish, a draft, is refused.
    /// </summary>
    [Fact]
    public void Unpublish_ADraft_IsRefused()
    {
        var (session, _) = Sessions.ReadyDraft();

        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.NotPublished);
    }

    /// <summary>The first start ends the right to unpublish, even between occurrences.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void Unpublish_FromTheFirstStart_LeavesTheSessionPublished(int hoursLater)
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var start = session.Occurrences.Min(day => day.Schedule.StartsAt);

        session.Unpublish(start.AddHours(hoursLater)).ShouldContainError(TrainingSessionErrorCodes.AlreadyStarted);

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.DomainEvents.Should().BeEmpty();
        calendar.Commitments.Should().HaveCount(2);
    }

    /// <summary>
    /// A session that has begun stays begun: a plain move is refused, and a recorded one keeps the
    /// first start, so neither opens the way back to a draft.
    /// </summary>
    [Fact]
    public void Unpublish_AfterTheClassOfABegunSessionIsMoved_IsRefused()
    {
        var (session, calendar) = Sessions.Published();
        var day = session.Occurrences.Single();
        var after = day.Schedule.StartsAt.AddMinutes(5);

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, day.Id, Moments.ScheduleIn(days: 37), after)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceBegun);
        session.Unpublish(after).ShouldContainError(TrainingSessionErrorCodes.AlreadyStarted);

        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, day.Id,
            Moments.ScheduleIn(days: 37), RescheduleReason.Unforeseen, Cancellations.Trainer, after).ShouldBeSuccess();
        session.Unpublish(after).ShouldContainError(TrainingSessionErrorCodes.AlreadyStarted);
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, day.Id, Moments.ScheduleIn(days: 38), after)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceBegun);

        session.Status.Should().Be(TrainingSessionStatus.Published);
        day.Schedule.Should().Be(Moments.ScheduleIn(days: 37));
    }

    /// <summary>
    /// From its first start, during it and once it is over, an occurrence of a published session is
    /// neither moved by an ordinary edit nor removed, and the refusal changes nothing.
    /// </summary>
    /// <param name="minutesAfterTheStart">When the edit is asked, counted from the first start.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(180)]
    public void APublishedOccurrence_FromItsStart_IsNeitherMovedNorRemoved(int minutesAfterTheStart)
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var first = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        var now = first.Schedule.StartsAt.AddMinutes(minutesAfterTheStart);

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, first.Id, Moments.ScheduleIn(days: 37), now)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceBegun);
        TrainingSessionPlanningDomainService.RemoveOccurrence(session, calendar, first.Id, now)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceBegun);

        first.Schedule.Should().Be(Moments.ScheduleIn(days: 30));
        session.Occurrences.Should().HaveCount(2);
        session.DomainEvents.Should().BeEmpty();
        calendar.Commitments.Select(commitment => commitment.Schedule)
            .Should().BeEquivalentTo([Moments.ScheduleIn(days: 30), Moments.ScheduleIn(days: 31)]);
        session.Unpublish(now).ShouldContainError(TrainingSessionErrorCodes.AlreadyStarted);
    }

    /// <summary>
    /// Until its start an occurrence is still moved and removed by an ordinary edit, even in a
    /// session whose first class has begun.
    /// </summary>
    [Fact]
    public void APublishedOccurrence_BeforeItsStart_IsStillMovedAndRemoved()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var first = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        var second = session.Occurrences.Single(day => day != first);

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, first.Id, Moments.ScheduleIn(days: 30, hours: 1), first.Schedule.StartsAt.AddTicks(-1))
            .ShouldBeSuccess();
        var underWay = first.Schedule.StartsAt;
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, second.Id, Moments.ScheduleIn(days: 37), underWay)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RemoveOccurrence(
                session, calendar, second.Id, second.Schedule.StartsAt.AddTicks(-1))
            .ShouldBeSuccess();

        session.Occurrences.Should().ContainSingle().Which.Should().Be(first);
        session.Unpublish(underWay).ShouldContainError(TrainingSessionErrorCodes.AlreadyStarted);
    }

    /// <summary>A draft was offered to nobody, so a date that has passed is still corrected or taken out.</summary>
    [Fact]
    public void ADraftOccurrence_WhoseDateHasPassed_IsStillMovedAndRemoved()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        var day = session.OnlyOccurrenceId();

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, day, Moments.ScheduleIn(days: 37), Moments.Now.AddDays(31))
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RemoveOccurrence(session, calendar, day, Moments.Now.AddDays(38))
            .ShouldBeSuccess();

        session.Occurrences.Should().BeEmpty();
    }

    /// <summary>Moving a day after a late settlement cannot give the old verdict to a new period.</summary>
    [Fact]
    public void ChangeEnrollmentPeriod_AfterSettlementAndAReschedule_IsRefused()
    {
        var (session, calendar) = Sessions.Published();
        var start = session.Occurrences.Single().Schedule.StartsAt;
        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, start).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, session.OnlyOccurrenceId(),
            Moments.ScheduleIn(40), RescheduleReason.Unforeseen, Cancellations.Trainer, start).ShouldBeSuccess();
        var original = session.EnrollmentPeriod;
        var later = EnrollmentPeriod.Create(start, start.AddDays(5)).ShouldBeSuccess();

        session.ChangeEnrollmentPeriod(later, start).ShouldContainError(TrainingSessionErrorCodes.EnrollmentPeriodFrozen);

        session.EnrollmentPeriod.Should().Be(original);
        session.EnrollmentSettled.Should().BeTrue();
    }

    /// <summary>
    /// Unpublish, a session that is over, is refused.
    /// </summary>
    [Fact]
    public void Unpublish_ASessionThatIsOver_IsRefused()
    {
        var (session, _) = Sessions.Published();

        session.Unpublish(Moments.Now.AddDays(31)).ShouldContainError(TrainingSessionErrorCodes.AlreadyOver);

        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// Unpublish, a session kept for its participants, is refused even once they all left: such a
    /// session is never published again, so it has no draft to return to.
    /// </summary>
    [Fact]
    public void Unpublish_ASessionKeptForItsParticipants_IsRefused()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();
        session.ReleaseSeat(DeliveryChoice.Onsite, [], Moments.Now).ShouldBeSuccess();

        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.SessionKeptForParticipants);

        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// Cancel, a published session, cancels it and keeps its seats.
    /// </summary>
    [Fact]
    public void Cancel_APublishedSession_CancelsItAndKeepsItsSeats()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1);
    }

    /// <summary>
    /// Cancel, a draft, is refused.
    /// </summary>
    [Fact]
    public void Cancel_ADraft_IsRefused()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.Cancel(
                session, calendar, Cancellations.ByTheTrainer(Moments.Now))
            .ShouldContainError(TrainingSessionErrorCodes.NotPublished);

        session.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>
    /// A canceled session, refuses every change.
    /// </summary>
    [Fact]
    public async Task ACanceledSession_RefusesEveryChange()
    {
        var (session, calendar) = Sessions.Published();
        var occurrenceId = session.OnlyOccurrenceId();
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();

        Result[] refusals =
        [
            TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now)),
            await TrainingSessionPlanningDomainService.PublishAsync(session, calendar, Offers.OnOffer, Moments.Now),
            session.Unpublish(Moments.Now),
            TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 40), Moments.Now),
            TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 40), Moments.Now),
            TrainingSessionPlanningDomainService.RemoveOccurrence(session, calendar, occurrenceId, Moments.Now),
            TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                occurrenceId, Moments.ScheduleIn(days: 40), RescheduleReason.Planned, UserId.Generate(), Moments.Now),
            TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Remote(), Moments.Now),
            session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now),
            session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()),
            session.ChangePrice(Prices.Standard),
            session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now),
        ];

        foreach (var result in refusals)
        {
            result.ShouldContainError(TrainingSessionErrorCodes.Canceled);
        }

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
    }

    private sealed class RecordingOffer(List<TrainingId> asked) : ITrainingOffer
    {
        public Task<bool> IsOnOfferAsync(TrainingId trainingId, CancellationToken cancellationToken = default)
        {
            asked.Add(trainingId);

            return Task.FromResult(true);
        }
    }
}
