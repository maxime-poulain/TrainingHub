using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>
/// ENR-85 to ENR-89. A participant shares practical needs from a closed list, with an explicit
/// consent, and the request is deleted as soon as it is no longer needed (ADR 0202).
/// </summary>
public sealed class AccommodationRequestTests
{
    private readonly TrainingSession _session;
    private readonly TrainerCalendar _calendar;
    private readonly Enrollment _enrollment;
    private readonly TrainingOccurrence _first;
    private readonly TrainingOccurrence _second;

    /// <summary>One participant enrolled in a session of two days.</summary>
    public AccommodationRequestTests()
    {
        (_session, _calendar) = Sessions.PublishedOverTwoDays();
        _enrollment = Enroll(_session);
        var days = _session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        (_first, _second) = (days[0], days[1]);
    }

    /// <summary>The list is closed: five needs, and nothing else is recognized.</summary>
    [Fact]
    public void Need_IsOneOfTheFiveOffered()
    {
        AccommodationNeed.All.Select(need => need.Name).Should().Equal(
            "StepFreeAccess", "AdaptedSeating", "CaptionsOrWrittenSupport", "LargePrint", "ExtraBreaks");

        foreach (var need in AccommodationNeed.All)
        {
            AccommodationNeed.Create(need.Name).ShouldBeSuccess().Should().BeSameAs(need);
        }
    }

    /// <summary>A sentence is refused, and the refusal never repeats it: it could describe an illness.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("largeprint")]
    [InlineData("I have multiple sclerosis")]
    public void Need_OutsideTheList_IsRefusedWithoutRepeatingIt(string? name)
    {
        var result = AccommodationNeed.Create(name);

        result.ShouldContainError(EnrollmentErrorCodes.UnknownAccommodationNeed);
        result.Match(_ => "", errors => string.Concat(errors.Select(error => error.ErrorMessage)))
            .Should().Be("Choose your needs from the list offered.");
    }

    /// <summary>Without the participant's agreement there is no consent, so no request can be built.</summary>
    [Fact]
    public void Consent_ExistsOnlyWhenGiven()
    {
        AccommodationConsent.Create(false, Moments.Now).ShouldContainError(EnrollmentErrorCodes.AccommodationConsentRequired);

        var consent = AccommodationConsent.Create(true, Moments.Now.ToOffset(TimeSpan.FromHours(2))).ShouldBeSuccess();
        consent.GivenAt.Should().Be(Moments.Now);
        consent.GivenAt.Offset.Should().Be(TimeSpan.Zero);
        consent.Should().NotBe(AccommodationConsent.Create(true, Moments.Now.AddTicks(1)).ShouldBeSuccess());
    }

    /// <summary>A request names at least one need, each once, in the order they are offered.</summary>
    [Fact]
    public void Request_KeepsEachNeedOnce_AndNeedsOne()
    {
        var consent = AccommodationConsent.Create(true, Moments.Now).ShouldBeSuccess();
        AccommodationRequest.Create([], consent).ShouldContainError(EnrollmentErrorCodes.NoAccommodationNeed);

        var request = Request(Moments.Now, AccommodationNeed.ExtraBreaks, AccommodationNeed.StepFreeAccess, AccommodationNeed.ExtraBreaks);

        request.Needs.Should().Equal(AccommodationNeed.StepFreeAccess, AccommodationNeed.ExtraBreaks);
        request.Should().Be(Request(Moments.Now, AccommodationNeed.StepFreeAccess, AccommodationNeed.ExtraBreaks))
            .And.NotBe(Request(Moments.Now, AccommodationNeed.StepFreeAccess));
    }

    /// <summary>A change replaces the needs and the consent. Nothing is announced and nothing older is kept.</summary>
    [Fact]
    public void Request_Again_ReplacesThePreviousOneInSilence()
    {
        _enrollment.ClearDomainEvents();
        Ask(_enrollment, AccommodationNeed.LargePrint).ShouldBeSuccess();

        var changed = Request(Moments.Now.AddDays(1), AccommodationNeed.StepFreeAccess);
        _enrollment.RequestAccommodations(_session, changed, Moments.Now.AddDays(1)).ShouldBeSuccess();

        _enrollment.AccommodationRequest.Should().Be(changed);
        _enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        _enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Withdrawing deletes the request and leaves the seat. Asking twice changes nothing more.</summary>
    [Fact]
    public void Delete_LeavesTheEnrollmentAndNoTrace()
    {
        Ask(_enrollment).ShouldBeSuccess();
        _enrollment.ClearDomainEvents();

        _enrollment.DeleteAccommodationRequest().ShouldBeSuccess();
        _enrollment.DeleteAccommodationRequest().ShouldBeSuccess();

        _enrollment.AccommodationRequest.Should().BeNull();
        _enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        _enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>A request is accepted until the end of the participant's last class, exclusive.</summary>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public void Request_AroundTheEndOfTheLastClass_IsRefusedFromThatInstant(int ticks, bool accepted)
        => Answers(_enrollment, _second.Schedule.EndsAt.AddTicks(ticks), accepted);

    /// <summary>A class declined is not attended, so it leaves nothing to arrange.</summary>
    [Fact]
    public void Request_WhenOnlyADeclinedClassIsLeft_IsRefused()
    {
        TrainingSessionPlanningDomainService.RescheduleOccurrence(_session, _calendar, _second.Id, Moments.ScheduleIn(40),
            RescheduleReason.Planned, UserId.Generate(), Moments.Now.AddMinutes(1)).ShouldBeSuccess();
        EnrollmentDomainService.DeclineOccurrence(_session, _enrollment, _second.Id, _second.Schedule.StartsAt,
            Moments.Now.AddHours(1)).ShouldBeSuccess();

        Answers(_enrollment, _first.Schedule.EndsAt.AddTicks(-1), accepted: true);
        Answers(_enrollment, _first.Schedule.EndsAt, accepted: false);
    }

    /// <summary>
    /// ENR-86. Nobody is expected at a class missed on break, so it leaves nothing to arrange until the
    /// participant returns early. A request made before the break stays, with the seat (ADR 0199).
    /// </summary>
    [Fact]
    public void Request_WhenOnlyClassesOnBreakAreLeft_WaitsForAnEarlyReturn()
    {
        var (session, calendar) = Sessions.PublishedWeekly(3);
        var enrollment = Enroll(session);
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        var before = Request(Moments.Now);
        enrollment.RequestAccommodations(session, before, Moments.Now).ShouldBeSuccess();
        Breaks.Take(session, enrollment, missed: 1, back: 2).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.CancelOccurrence(
            session, calendar, days[2].Id, Cancellations.ByTheTrainer(Moments.Now.AddHours(1)), []).ShouldBeSuccess();
        var firstIsOver = days[0].Schedule.EndsAt;

        enrollment.RequestAccommodations(session, Request(firstIsOver), firstIsOver)
            .ShouldContainError(EnrollmentErrorCodes.NothingToAccommodate);
        enrollment.AccommodationRequest.Should().Be(before);

        EnrollmentDomainService.ReturnFromBreak(session, enrollment, firstIsOver).ShouldBeSuccess();
        enrollment.RequestAccommodations(session, Request(firstIsOver), firstIsOver).ShouldBeSuccess();
        enrollment.AccommodationRequest.Should().Be(Request(firstIsOver));
    }

    /// <summary>A class that waits for a new date is still to be held, however old its last date is.</summary>
    [Fact]
    public void Request_WhileAClassAwaitsItsDate_IsAccepted()
    {
        TrainingSessionPlanningDomainService.PostponeWithoutDate(_session, _calendar, _second.Id, Moments.Now.AddHours(1))
            .ShouldBeSuccess();

        Answers(_enrollment, _second.Schedule.EndsAt.AddDays(10), accepted: true);
    }

    /// <summary>
    /// Every way an enrollment ends deletes its request in the same change, so no caller can forget
    /// it, and none lets another one in afterwards.
    /// </summary>
    [Theory]
    [InlineData("withdraw")]
    [InlineData("erase")]
    [InlineData("refuse")]
    [InlineData("leave")]
    [InlineData("exclude")]
    [InlineData("cancel")]
    [InlineData("transfer")]
    public async Task EndingTheEnrollment_DeletesTheRequest(string ending)
    {
        Ask(_enrollment).ShouldBeSuccess();

        await EndAsync(ending);

        _enrollment.Status.Should().NotBe(EnrollmentStatus.Confirmed);
        _enrollment.AccommodationRequest.Should().BeNull();
        Ask(_enrollment).ShouldContainError(EnrollmentErrorCodes.NotActive);
        _enrollment.AccommodationRequest.Should().BeNull();
    }

    /// <summary>A transfer shares nothing with the other session: a consent covers one session.</summary>
    [Fact]
    public async Task Transfer_DoesNotCarryTheRequest()
    {
        Ask(_enrollment).ShouldBeSuccess();

        (await TransferAsync()).AccommodationRequest.Should().BeNull();
    }

    /// <summary>An exclusion corrected afterwards gives the seat back, never the deleted request.</summary>
    [Fact]
    public async Task Reinstate_DoesNotBringTheRequestBack()
    {
        Ask(_enrollment).ShouldBeSuccess();
        await EndAsync("exclude");

        EnrollmentDomainService.Reinstate(_session, _enrollment, UserId.Generate(), true, _first.Schedule.EndsAt,
            Justifications.Of("Wrong participant")).ShouldBeSuccess();

        _enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        _enrollment.AccommodationRequest.Should().BeNull();
    }

    /// <summary>Unlinking a participant leaves no request, whatever state the enrollment is in.</summary>
    [Fact]
    public void Unlink_DeletesTheRequest()
    {
        Ask(_enrollment).ShouldBeSuccess();

        _enrollment.UnlinkExpiredParticipant(Moments.Now, Moments.Now.AddYears(3)).ShouldBeSuccess();

        _enrollment.AccommodationRequest.Should().BeNull();
    }

    /// <summary>A session that is completed or canceled takes no new request.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Request_ForASessionThatEnded_IsRefused(bool completed)
    {
        (completed
            ? _session.Complete([_first.Id, _second.Id])
            : TrainingSessionPlanningDomainService.Cancel(_session, _calendar, Cancellations.ByTheTrainer(Moments.Now))).ShouldBeSuccess();

        Answers(_enrollment, Moments.Now, accepted: false);
    }

    /// <summary>The caller hands the enrollment its own session.</summary>
    [Fact]
    public void Request_WithAnotherSession_IsADefect()
    {
        var act = () => _enrollment.RequestAccommodations(Sessions.Published().Session, Request(Moments.Now), Moments.Now);

        act.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// SES-29. A place changed after the consent has to be checked again, and one changed before was
    /// already the place the participant asked for.
    /// </summary>
    [Fact]
    public void Request_KnowsTheClassesThatMovedAfterIt()
    {
        var movedAt = Moments.Now.AddHours(1);
        TrainingSessionPlanningDomainService.ChangeVenue(_session, _calendar, _first.Id, Deliveries.Elsewhere(),
            Deliveries.BurstPipe(), UserId.Generate(), movedAt).ShouldBeSuccess();

        Request(movedAt.AddTicks(-1)).PrecedesAMoveOf(_first).Should().BeTrue();
        Request(movedAt).PrecedesAMoveOf(_first).Should().BeTrue("a tie is checked rather than missed");
        Request(movedAt.AddTicks(1)).PrecedesAMoveOf(_first).Should().BeFalse();
        Request(Moments.Now).PrecedesAMoveOf(_second).Should().BeFalse();
    }

    private void Answers(Enrollment enrollment, DateTimeOffset now, bool accepted)
    {
        var result = enrollment.RequestAccommodations(_session, Request(now), now);

        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldContainError(EnrollmentErrorCodes.NothingToAccommodate);
        }

        (enrollment.AccommodationRequest?.Consent.GivenAt == now).Should().Be(accepted);
    }

    private async Task EndAsync(string ending)
    {
        var begun = _first.Schedule.StartsAt.AddMinutes(1);
        switch (ending)
        {
            case "withdraw":
                EnrollmentDomainService.Withdraw(_session, _enrollment, Moments.Now).ShouldBeSuccess();
                break;
            case "erase":
                EnrollmentDomainService.WithdrawTheErasedAccount(_session, _enrollment, Moments.Now).ShouldBeSuccess();
                break;
            case "refuse":
                EnrollmentDomainService.Refuse(_session, _enrollment,
                    ConductMotive.Create("NotActive", null).ShouldBeSuccess(), Moments.Now).ShouldBeSuccess();
                break;
            case "leave":
                EnrollmentDomainService.Leave(_session, _enrollment, begun).ShouldBeSuccess();
                break;
            case "exclude":
                EnrollmentDomainService.Exclude(_session, _enrollment, UserId.Generate(), null, true,
                    ExclusionMotive.Create("Theft", "Explained at the meeting").ShouldBeSuccess(), begun).ShouldBeSuccess();
                break;
            case "cancel":
                TrainingSessionPlanningDomainService.Cancel(_session, _calendar, Cancellations.ByTheTrainer(Moments.Now))
                    .ShouldBeSuccess();
                EnrollmentDomainService.CancelWithItsSession(_session, _enrollment).ShouldBeSuccess();
                break;
            default:
                await TransferAsync();
                break;
        }
    }

    private async Task<Enrollment> TransferAsync()
    {
        var (destination, calendar) = Sessions.ReadyDraft(training: _session.TrainingId);
        destination.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();

        return (await EnrollmentDomainService.EnrollAsync(destination, EnrollmentId.Generate(), _enrollment.Participant, null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now,
            transferFrom: (_session, _enrollment))).ShouldBeSuccess();
    }

    private Result Ask(Enrollment enrollment, params AccommodationNeed[] needs)
        => enrollment.RequestAccommodations(_session, Request(Moments.Now, needs), Moments.Now);

    private static AccommodationRequest Request(DateTimeOffset givenAt, params AccommodationNeed[] needs)
        => AccommodationRequest.Create(needs.Length == 0 ? [AccommodationNeed.StepFreeAccess] : needs,
            AccommodationConsent.Create(true, givenAt).ShouldBeSuccess()).ShouldBeSuccess();

    private static Enrollment Enroll(TrainingSession session)
        => EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(), null,
                DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)
            .GetAwaiter().GetResult().ShouldBeSuccess();
}
