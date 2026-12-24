using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates;

// ENR-100 to ENR-104. The place a proposal holds, the minimum it leaves alone and the three proposals of an absence (ADR 0211).
public sealed partial class MakeUpTests
{
    private DateTimeOffset Deadline => _asked + MakeUp.ConfirmationDelay;

    /// <summary>AC-ENR-83. A proposal holds one of ten places for three days, and no answer gives it back and uses one proposal.</summary>
    [Fact]
    public async Task Proposal_HoldsOnePlaceOfTheRoom_UntilNobodyAnswered()
    {
        var host = HostOf(seats: 10, minimum: 5, participants: 3);
        var makeUp = await ProposedAsync(host);
        PlacesLeft(host).Should().Be(6);

        EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, Deadline.AddTicks(-1)).ShouldBeSuccess();
        PlacesLeft(host).Should().Be(6, "three days have not passed");

        EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, Deadline).ShouldBeSuccess();
        PlacesLeft(host).Should().Be(7);
        makeUp.SpentProposals.Count.Should().Be(1);
        makeUp.Status.Should().Be(MakeUpStatus.Requested);
        makeUp.ConfirmBy.Should().Be(Deadline, "both sides read that the time to answer has passed");
        makeUp.Seat.Should().BeNull();

        EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, Deadline).ShouldBeSuccess();
        PlacesLeft(host).Should().Be(7, "a place is given back once");
        makeUp.SpentProposals.Count.Should().Be(1);
    }

    /// <summary>AC-ENR-84. The places left by the guests must reach the minimum, whatever the number enrolled.</summary>
    [Theory]
    [InlineData(10, 3, false)]
    [InlineData(10, 7, false)]
    [InlineData(9, 3, true)]
    [InlineData(9, 7, true)]
    public async Task Proposal_InARoomAlone_LeavesTheMinimumReachable(int minimum, int participants, bool accepted)
    {
        var host = HostOf(seats: 10, minimum, participants);
        var makeUp = (await RequestAsync()).ShouldBeSuccess();

        ExpectOrRefuse(await ProposeAsync(host, makeUp), accepted, TrainingSessionErrorCodes.GuestsLeaveTooFewSeats);

        PlacesLeft(host).Should().Be(10 - participants - (accepted ? 1 : 0));
        makeUp.Status.Should().Be(accepted ? MakeUpStatus.Proposed : MakeUpStatus.Requested);
    }

    /// <summary>ENR-101. A second guest is judged with the first, while a remote room leaves the minimum out of reach of nobody.</summary>
    [Fact]
    public async Task Proposal_ToASecondGuest_CountsTheFirst()
    {
        var room = HostOf(seats: 10, minimum: 9, participants: 0);
        await ProposedAsync(room);
        var second = (await RequestAsync()).ShouldBeSuccess();
        (await ProposeAsync(room, second)).ShouldContainError(TrainingSessionErrorCodes.GuestsLeaveTooFewSeats);

        var hybrid = HostOf(seats: 10, minimum: 10, participants: 0, Deliveries.Hybrid(onsiteSeats: 10));
        (await ProposeAsync(hybrid, second)).ShouldBeSuccess();
        second.Seat.Should().Be(DeliveryChoice.Onsite);
    }

    /// <summary>
    /// AC-ENR-90. In a room of ten with a minimum of ten, ten enroll and two leave. At the close of enrollment, a guest may
    /// take one of their places once the settlement has confirmed the session, and not while it is still to come.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Proposal_AroundTheSettlement_IsHeldToTheMinimumUntilThen(bool settled)
    {
        var host = HostOf(seats: 10, minimum: 10, participants: 10, closesAt: Close);
        CloseThenLetTwoLeave(host, settled);
        var makeUp = (await RequestAsync()).ShouldBeSuccess();

        ExpectOrRefuse(await ProposeAsync(host, makeUp, Close), settled, TrainingSessionErrorCodes.GuestsLeaveTooFewSeats);

        PlacesLeft(host).Should().Be(settled ? 1 : 2);
        Day(host).Occupancy.OnsiteGuests.Should().Be(settled ? 1 : 0);
    }

    /// <summary>ENR-101. Once the session is confirmed, a place free on that date is still needed.</summary>
    [Fact]
    public async Task Proposal_OnceEnrollmentIsSettled_StillNeedsAFreePlace()
    {
        var host = HostOf(seats: 2, minimum: 1, participants: 2, closesAt: Close);
        TrainingSessionPlanningDomainService.SettleEnrollment(host.Session, host.Calendar, Close).ShouldBeSuccess();
        var makeUp = (await RequestAsync()).ShouldBeSuccess();

        (await ProposeAsync(host, makeUp, Close)).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
    }

    /// <summary>ENR-101. A smaller room, for the whole session or for one date, is held to the guests and the minimum until the settlement alone.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SmallerRoom_AroundTheSettlement_IsHeldToTheMinimumUntilThen(bool settled)
    {
        var host = HostOf(seats: 10, minimum: 9, participants: 9, closesAt: Close);
        var makeUp = await ProposedAsync(host);
        (await ConfirmAsync(host, makeUp)).ShouldBeSuccess();
        CloseThenLetTwoLeave(host, settled);

        ExpectOrRefuse(Room(9), settled, TrainingSessionErrorCodes.GuestsLeaveTooFewSeats);
        host.Session.Delivery!.OnsiteCapacity!.Seats.Should().Be(settled ? 9 : 10);
        Room(10).ShouldBeSuccess();

        ExpectOrRefuse(TrainingSessionPlanningDomainService.ChangeVenue(host.Session, host.Calendar, Day(host).Id,
            Deliveries.Elsewhere(9), Deliveries.BurstPipe(), UserId.Generate(), Close), settled, TrainingSessionErrorCodes.GuestsLeaveTooFewSeats);

        (Day(host).ReplacementVenue is not null).Should().Be(settled);

        Result Room(int seats) => TrainingSessionPlanningDomainService.ChangeDelivery(host.Session, host.Calendar, Deliveries.Onsite(seats), Close);
    }

    /// <summary>AC-ENR-85. A full room of a hybrid session sends the guest to the remote seat, and nobody loses theirs.</summary>
    [Fact]
    public async Task Proposal_InAFullHybridRoom_HoldsARemoteSeat()
    {
        var host = HostOf(seats: 2, minimum: 2, participants: 2, Deliveries.Hybrid(onsiteSeats: 2));

        var makeUp = await ProposedAsync(host);

        makeUp.Seat.Should().Be(DeliveryChoice.Remote);
        Counted(host).Should().Be((2, 0, 1));
        host.Session.Occupancy.Onsite.Should().Be(2);
    }

    /// <summary>
    /// ENR-102. A guest held remotely takes the room only when it has a place, and keeps the remote one otherwise.
    /// </summary>
    [Fact]
    public async Task Confirmation_InAFullRoom_IsRefused_AndKeepsTheRemoteSeatHeld()
    {
        var host = HostOf(seats: 1, minimum: 1, participants: 1, Deliveries.Hybrid(onsiteSeats: 1));
        var makeUp = await ProposedAsync(host);

        (await ConfirmAsync(host, makeUp, seat: DeliveryChoice.Onsite)).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);

        Counted(host).Should().Be((1, 0, 1));
        makeUp.Status.Should().Be(MakeUpStatus.Proposed);
        makeUp.Seat.Should().Be(DeliveryChoice.Remote);
    }

    /// <summary>ENR-102, WAI-04. The place in the room left for a remote seat goes to the waiting list.</summary>
    [Fact]
    public async Task Confirmation_OfARemoteSeat_OffersThePlaceLeftToTheWaitingList()
    {
        var host = HostOf(seats: 1, minimum: 1, participants: 0, Deliveries.Hybrid(onsiteSeats: 1));
        var makeUp = await ProposedAsync(host);
        (await JoinAsync(host, UserId.Generate())).ShouldBeSuccess();
        host.Session.WaitingEntries.Single().ExpiresAt.Should().BeNull("the held place is not free");

        (await ConfirmAsync(host, makeUp, seat: DeliveryChoice.Remote)).ShouldBeSuccess();

        host.Session.WaitingEntries.Single().ExpiresAt.Should().NotBeNull();
    }

    /// <summary>
    /// ENR-100. A class where the participant already has a make-up place is not proposed to them again, for whichever
    /// absence. A request that awaits nobody any more answers that first.
    /// </summary>
    [Fact]
    public async Task Proposal_OfAClassWhereTheyAlreadyHaveAPlace_IsRefused()
    {
        var host = Host();
        var makeUp = (await RequestAsync()).ShouldBeSuccess();
        makeUp.ClearDomainEvents();

        (await ProposeAgainAsync()).ShouldContainError(MakeUpErrorCodes.PlaceAlreadyHeld);

        makeUp.Status.Should().Be(MakeUpStatus.Requested);
        makeUp.DomainEvents.Should().BeEmpty();
        Day(host).Occupancy.Should().Be(OccurrenceOccupancy.Empty);
        (await ProposeAsync(host, makeUp)).ShouldBeSuccess();
        (await ProposeAgainAsync()).ShouldContainError(MakeUpErrorCodes.Changed);

        Task<Result> ProposeAgainAsync() => EnrollmentDomainService.ProposeMakeUpAsync(host.Session, Day(host).Id, makeUp, _enrollment,
            host.Session.TrainerId, new EnrollmentQuestions(holdsAMakeUpPlace: true), _asked);
    }

    /// <summary>ENR-104. A class is proposed from the instant enrollment opens to everybody, and never sooner.</summary>
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    public async Task Proposal_AroundTheOpeningOfEnrollment_WaitsForIt(int ticks, bool accepted)
    {
        var host = Host();
        host.Session.ChangeEnrollmentPeriod(
                EnrollmentPeriod.Create(_asked.AddTicks(-ticks), Day(host).Schedule.StartsAt.AddHours(-1)).ShouldBeSuccess(), Moments.Now)
            .ShouldBeSuccess();
        var makeUp = (await RequestAsync()).ShouldBeSuccess();

        ExpectOrRefuse(await ProposeAsync(host, makeUp), accepted, TrainingSessionErrorCodes.EnrollmentNotOpen);

        Day(host).Occupancy.Total.Should().Be(accepted ? 1 : 0);
    }

    /// <summary>ENR-104. An opening the trainer moves later takes no place back, and its guest does not wait for it.</summary>
    [Fact]
    public async Task PlaceHeld_WhenTheOpeningMovesLater_StaysAndMayBeConfirmedBeforeIt()
    {
        var host = Host();
        var makeUp = await ProposedAsync(host);

        host.Session.ChangeEnrollmentPeriod(
                EnrollmentPeriod.Create(_asked.AddHours(1), Day(host).Schedule.StartsAt.AddHours(-1)).ShouldBeSuccess(), _asked)
            .ShouldBeSuccess();
        Day(host).Occupancy.Total.Should().Be(1);

        (await ConfirmAsync(host, makeUp)).ShouldBeSuccess();
        makeUp.Status.Should().Be(MakeUpStatus.Booked);
        Day(host).Occupancy.Total.Should().Be(1);
    }

    /// <summary>
    /// ENR-104, WAI-13. While waiting members hold every seat before the opening, no make-up class is proposed there.
    /// At the opening those seats are free, whether or not the worker ran, and a proposal holds one.
    /// </summary>
    [Fact]
    public async Task Proposal_WhileWaitingMembersHoldEverySeat_WaitsForTheOpeningThatFreesThem()
    {
        var waitedFor = HostOf(seats: 2, minimum: 2, participants: 2);
        foreach (var member in Enumerable.Range(0, 3).Select(_ => UserId.Generate()))
        {
            (await JoinAsync(waitedFor, member)).ShouldBeSuccess();
        }

        var opening = _asked.AddDays(1);
        var host = Host(delivery: Deliveries.Onsite(3));
        host.Session.ChangeEnrollmentPeriod(
                EnrollmentPeriod.Create(opening, Day(host).Schedule.StartsAt.AddHours(-1)).ShouldBeSuccess(), Moments.Now)
            .ShouldBeSuccess();
        (await EnrollmentDomainService.OfferPrioritySeatsAsync(host.Session, [waitedFor.Session], new ParticipantVerifications(),
            new EnrollmentQuestions(), (_, _) => Task.FromResult<TrainerId?>(null), _asked)).ShouldBeSuccess();
        host.Session.WaitingEntries.Should().HaveCount(3).And.OnlyContain(entry => entry.ExpiresAt == opening);
        var makeUp = (await RequestAsync()).ShouldBeSuccess();

        (await ProposeAsync(host, makeUp, opening.AddTicks(-1))).ShouldContainError(TrainingSessionErrorCodes.EnrollmentNotOpen);
        Counted(host).Should().Be((0, 0, 0));

        (await ProposeAsync(host, makeUp, opening)).ShouldBeSuccess();
        Counted(host).Should().Be((1, 1, 0));
    }

    /// <summary>
    /// ENR-103. What the participant refuses, leaves unanswered, gives up or misses counts. What the trainer moves,
    /// cancels or refuses does not, nor does a request nobody answered. A class without a date or a trainer costs
    /// nothing either, whatever the participant does about it.
    /// </summary>
    [Theory]
    [InlineData("Declined", 1)]
    [InlineData("Unanswered", 1)]
    [InlineData("GivenUp", 1)]
    [InlineData("GivenUpAfterANewDate", 1)]
    [InlineData("Missed", 1)]
    [InlineData("TakenBack", 0)]
    [InlineData("RefusedByTheTrainer", 0)]
    [InlineData("Canceled", 0)]
    [InlineData("ProposalCanceled", 0)]
    [InlineData("MovedThenDeclined", 0)]
    [InlineData("MovedThenUnanswered", 0)]
    [InlineData("MovedTooFar", 0)]
    [InlineData("UnansweredWithoutADate", 0)]
    [InlineData("UnansweredWithoutATrainer", 0)]
    [InlineData("UnansweredOnceATrainerIsFound", 1)]
    [InlineData("DeclinedWithoutADate", 0)]
    [InlineData("DeclinedWithoutATrainer", 0)]
    [InlineData("GivenUpWithoutADate", 0)]
    [InlineData("GivenUpWithoutATrainer", 0)]
    [InlineData("Closed", 0)]
    public async Task Proposals_AreUsedByTheParticipantAlone(string story, int used)
    {
        var host = Host();
        var makeUp = story is "TakenBack" or "RefusedByTheTrainer" ? (await RequestAsync()).ShouldBeSuccess()
            : story is "Missed" or "Canceled" || story.StartsWith("GivenUp", StringComparison.Ordinal) ? await BookedAsync(host)
            : await ProposedAsync(host);
        if (story.EndsWith("WithoutADate", StringComparison.Ordinal))
        {
            TrainingSessionPlanningDomainService.PostponeWithoutDate(host.Session, host.Calendar, Day(host).Id, _asked).ShouldBeSuccess();
        }
        else if (story.EndsWith("WithoutATrainer", StringComparison.Ordinal) || story is "UnansweredOnceATrainerIsFound")
        {
            host.Session.RequestReplacement([Day(host).Id], _asked).ShouldBeSuccess();
        }

        switch (story)
        {
            case "Declined" or "GivenUp" or "TakenBack" or "DeclinedWithoutADate" or "DeclinedWithoutATrainer"
                or "GivenUpWithoutADate" or "GivenUpWithoutATrainer":
                EnrollmentDomainService.CancelMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                break;
            case "UnansweredOnceATrainerIsFound":
                FindATrainer(host);
                EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, Deadline).ShouldBeSuccess();
                break;
            case "Unanswered" or "UnansweredWithoutADate" or "UnansweredWithoutATrainer":
                EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, Deadline).ShouldBeSuccess();
                break;
            case "GivenUpAfterANewDate":
                Reschedule(host, daysLater: 7, _asked);
                EnrollmentDomainService.MoveMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                (await ConfirmAsync(host, makeUp)).ShouldBeSuccess();
                EnrollmentDomainService.CancelMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                break;
            case "Missed":
                (await RequestAsync(earlier: [makeUp], hostSheets: [SheetWithoutThem(host, makeUp)], now: Day(host).Schedule.EndsAt)).ShouldBeSuccess();
                break;
            case "RefusedByTheTrainer":
                EnrollmentDomainService.RefuseMakeUp(null, makeUp, _asked).ShouldBeSuccess();
                break;
            case "Canceled" or "ProposalCanceled":
                EnrollmentDomainService.ReopenMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                break;
            case "MovedThenDeclined":
                Reschedule(host, daysLater: 7, _asked);
                EnrollmentDomainService.MoveMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                EnrollmentDomainService.CancelMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                break;
            case "MovedThenUnanswered":
                Reschedule(host, daysLater: 7, _asked);
                EnrollmentDomainService.MoveMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, Deadline).ShouldBeSuccess();
                break;
            case "MovedTooFar":
                Reschedule(host, daysLater: 100, _asked);
                EnrollmentDomainService.MoveMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                break;
            default:
                EnrollmentDomainService.CloseMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                break;
        }

        makeUp.SpentProposals.Count.Should().Be(used);
        if (story is not ("Missed" or "Canceled" or "ProposalCanceled"))
        {
            Counted(host).Should().Be((0, 0, 0));
            makeUp.Seat.Should().Be(story.StartsWith("GivenUp", StringComparison.Ordinal) ? DeliveryChoice.Onsite : null);
        }
    }

    /// <summary>ENR-103. The move of one proposal excuses the answer to it, and no answer to the next one.</summary>
    [Fact]
    public async Task ANewProposal_AfterAMovedOneNobodyAnswered_CountsAgain()
    {
        var host = Host();
        var makeUp = await ProposedAsync(host);
        Reschedule(host, daysLater: 7, _asked);
        EnrollmentDomainService.MoveMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
        EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, Deadline).ShouldBeSuccess();
        makeUp.SpentProposals.Count.Should().Be(0);

        (await ProposeAsync(host, makeUp, Deadline)).ShouldBeSuccess();
        EnrollmentDomainService.CancelMakeUp(host.Session, makeUp, Deadline).ShouldBeSuccess();

        makeUp.SpentProposals.Count.Should().Be(1);
    }

    /// <summary>
    /// ENR-103. What the class was at the deadline decides, that instant included. A class postponed exactly then was
    /// still on, and one given a date exactly then had none until then.
    /// </summary>
    [Theory]
    [InlineData("PostponedAtTheDeadline", 1)]
    [InlineData("GivenADateAtTheDeadline", 0)]
    public async Task Silence_WhenTheClassChangesAtTheDeadline_CountsAsItStoodUntilThen(string story, int used)
    {
        var host = Host();
        var makeUp = await ProposedAsync(host);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(host.Session, host.Calendar, Day(host).Id,
            story is "PostponedAtTheDeadline" ? Deadline : _asked).ShouldBeSuccess();
        if (story is "GivenADateAtTheDeadline")
        {
            Reschedule(host, daysLater: 7, Deadline);
        }

        EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, Deadline).ShouldBeSuccess();

        makeUp.SpentProposals.Count.Should().Be(used);
    }

    /// <summary>ENR-83. A class moved to the ninetieth day exactly may still make up for the absence, and a tick later it may not.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task MovedClass_AroundNinetyDays_KeepsThePlaceAtThatInstant(int ticks, bool kept)
    {
        var host = Host();
        var makeUp = await ProposedAsync(host);
        var start = makeUp.ClosesAt.AddTicks(ticks);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(host.Session, host.Calendar, Day(host).Id,
            OccurrenceSchedule.Create(start, start.AddHours(3)).ShouldBeSuccess(), RescheduleReason.Planned, UserId.Generate(), _asked).ShouldBeSuccess();

        EnrollmentDomainService.MoveMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();

        makeUp.Status.Should().Be(kept ? MakeUpStatus.Proposed : MakeUpStatus.Requested);
        Counted(host).Should().Be(kept ? (1, 1, 0) : (0, 0, 0));
    }

    /// <summary>
    /// ENR-103. On every road to a seat, whoever enrolls where a place is held for them takes the seat in its place, and
    /// the request goes back to the trainer for free. Refused, the proposal and its place stay as they were.
    /// </summary>
    [Theory]
    [InlineData("Enrollment", true)]
    [InlineData("Enrollment", false)]
    [InlineData("Transfer", true)]
    [InlineData("Transfer", false)]
    [InlineData("WaitingListOffer", true)]
    [InlineData("WaitingListOffer", false)]
    [InlineData("LateInvitation", true)]
    [InlineData("LateInvitation", false)]
    public async Task Enrollment_OfWhoeverHasAPlaceHeld_TakesItsPlace(string road, bool accepted)
    {
        var participant = _enrollment.Participant;
        var now = _asked;
        LateOfferRevision? reviewed = null;
        (TrainingSession, Enrollment)? original = null;
        PlannedSession host;
        MakeUp makeUp;
        switch (road)
        {
            case "WaitingListOffer":
                host = HostOf(seats: 3, minimum: 1, participants: 3);
                (await JoinAsync(host, participant)).ShouldBeSuccess();
                Enrolled.TakeLast(2).ToList().ForEach(leaving => EnrollmentDomainService.Withdraw(host.Session, leaving, _asked).ShouldBeSuccess());
                makeUp = await ProposedAsync(host);
                break;
            case "LateInvitation":
                host = HostOf(seats: 3, minimum: 1, participants: 1, closesAt: Close);
                makeUp = await ProposedAsync(host);
                now = Close;
                host.Session.InviteAfterClose(participant, DeliveryChoice.Onsite, now).ShouldBeSuccess();
                reviewed = LateOfferRevision.For(host.Session, host.Session.LateApprovals.Single());
                break;
            default:
                host = HostOf(seats: 2, minimum: 1, participants: 1);
                makeUp = await ProposedAsync(host);
                if (road == "Transfer")
                {
                    var source = Host().Session;
                    original = (source, Enroll(source, participant));
                }

                break;
        }

        var enrolled = host.Session.Occupancy.Onsite;
        Counted(host).Should().Be((enrolled + 1, 1, 0));
        var (told, asked) = (host.Session.DomainEvents.Count, makeUp.DomainEvents.Count);

        var result = await EnrollThemAsync(host, [makeUp], now, host.Session.WaitingEntries.SingleOrDefault()?.Id, reviewed, original,
            accepted ? [] : [Appointment(Day(host).Schedule.StartsAt, Day(host).Schedule.EndsAt)]);

        ExpectOrRefuse(result, accepted, TrainingSessionErrorCodes.CommitmentConflict);
        Counted(host).Should().Be(accepted ? (enrolled + 1, 0, 0) : (enrolled + 1, 1, 0));
        host.Session.Occupancy.Onsite.Should().Be(accepted ? enrolled + 1 : enrolled);
        makeUp.Status.Should().Be(accepted ? MakeUpStatus.Requested : MakeUpStatus.Proposed);
        makeUp.Seat.Should().Be(accepted ? null : DeliveryChoice.Onsite);
        makeUp.ReopenedAt.Should().Be(accepted ? now : null);
        makeUp.SpentProposals.Should().Be(SpentProposals.None);
        makeUp.DomainEvents.Should().HaveCount(asked, "both sides read it on their screens");
        host.Session.DomainEvents.Should().HaveCount(told, "no place was offered to anybody");
    }

    /// <summary>
    /// ENR-103, WAI-04. The participant whose onsite place is held does not wait behind their own request for a seat, nor
    /// behind whoever asked after them. Whoever asked before still comes first, and a seat offered stays reserved.
    /// </summary>
    [Theory]
    [InlineData("Alone", true)]
    [InlineData("First", true)]
    [InlineData("Second", false)]
    [InlineData("SecondToAnOffer", true)]
    [InlineData("Offered", false)]
    public async Task Enrollment_OfWhoeverHasTheLastPlaceHeld_IsNotStoppedByTheirOwnRequestForASeat(string place, bool accepted)
    {
        var participant = _enrollment.Participant;
        var somebodyElse = UserId.Generate();
        var host = HostOf(seats: 3, minimum: 1, participants: 2);
        var makeUp = await ProposedAsync(host);
        foreach (var member in place switch
        {
            "Alone" or "Offered" => [participant],
            "First" => [participant, somebodyElse],
            _ => new[] { somebodyElse, participant }
        })
        {
            (await JoinAsync(host, member)).ShouldBeSuccess();
        }

        if (place is "SecondToAnOffer" or "Offered")
        {
            EnrollmentDomainService.Withdraw(host.Session, Enrolled[0], _asked).ShouldBeSuccess();
            host.Session.WaitingEntries.Should().ContainSingle(entry => entry.ExpiresAt != null)
                .Which.Member.Should().Be(place is "Offered" ? participant : somebodyElse);
        }

        var before = Counted(host);

        ExpectOrRefuse(await EnrollThemAsync(host, [makeUp], _asked), accepted, TrainingSessionErrorCodes.SeatsExhausted);

        Counted(host).Should().Be(accepted ? before with { Guests = 0 } : before);
        host.Session.WaitingEntries.Any(entry => entry.Member == participant).Should().Be(!accepted);
        host.Session.WaitingEntries.Any(entry => entry.Member == somebodyElse).Should().Be(place is not ("Alone" or "Offered"));
        makeUp.Status.Should().Be(accepted ? MakeUpStatus.Requested : MakeUpStatus.Proposed);
    }

    /// <summary>ENR-79, WAI-04. The place given back is owed to the member who waits, as it is when anybody else enrolls.</summary>
    [Fact]
    public async Task Enrollment_OfWhoeverHasTheLastPlaceHeld_NeverOvertakesTheWaitingList()
    {
        var host = HostOf(seats: 2, minimum: 1, participants: 1);
        var makeUp = await ProposedAsync(host);
        (await JoinAsync(host, UserId.Generate())).ShouldBeSuccess();

        (await EnrollThemAsync(host, [makeUp], _asked)).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);

        Counted(host).Should().Be((2, 1, 0));
        makeUp.Status.Should().Be(MakeUpStatus.Proposed);
        host.Session.WaitingEntries.Single().ExpiresAt.Should().BeNull("nothing changed, so nothing is offered");
    }

    /// <summary>ENR-103. Every place held there goes, and a proposal whose time was over still counts.</summary>
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    public async Task Enrollment_AroundTheDeadline_GivesBackEveryPlaceHeld(int ticks, int used)
    {
        var host = Host();
        var later = TrainingOccurrenceId.Generate();
        TrainingSessionPlanningDomainService.PlanOccurrence(host.Session, host.Calendar, later,
            OccurrenceSchedule.Create(_asked.AddDays(40), _asked.AddDays(40).AddHours(3)).ShouldBeSuccess(), _asked).ShouldBeSuccess();
        var second = (await RequestAsync()).ShouldBeSuccess();
        (await EnrollmentDomainService.ProposeMakeUpAsync(host.Session, later, second, _enrollment, host.Session.TrainerId,
            new EnrollmentQuestions(), _asked)).ShouldBeSuccess();
        MakeUp[] proposals = [await ProposedAsync(host), second];
        host.Session.Occurrences.Should().OnlyContain(day => day.Occupancy.Onsite == 1 && day.Occupancy.OnsiteGuests == 1);

        (await EnrollThemAsync(host, proposals, Deadline.AddTicks(ticks))).ShouldBeSuccess();

        host.Session.Occurrences.Should().OnlyContain(day => day.Occupancy.Onsite == 1 && day.Occupancy.OnsiteGuests == 0);
        proposals.Should().OnlyContain(makeUp => makeUp.Status == MakeUpStatus.Requested && makeUp.SpentProposals.Count == used);
    }

    /// <summary>
    /// ENR-103. Two places held in one class, from before a class could be proposed only once to a participant, both go
    /// when they enroll, and each is given back alone when they decline it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TwoPlacesAlreadyHeldInOneClass_AreGivenBackOneByOne(bool enrolling)
    {
        var host = Host();
        MakeUp[] proposals = [await ProposedAsync(host), await ProposedAsync(host)];
        Counted(host).Should().Be((2, 2, 0));

        if (enrolling)
        {
            (await EnrollThemAsync(host, proposals, _asked)).ShouldBeSuccess();
            Counted(host).Should().Be((1, 0, 0));
        }
        else
        {
            EnrollmentDomainService.CancelMakeUp(host.Session, proposals[0], _asked).ShouldBeSuccess();
            Counted(host).Should().Be((1, 1, 0));
            EnrollmentDomainService.LapseMakeUp(host.Session, proposals[1], Deadline).ShouldBeSuccess();
            Counted(host).Should().Be((0, 0, 0));
        }
    }

    /// <summary>ENR-103. The seat given back is the kind that was held, whatever seat they enroll in.</summary>
    [Fact]
    public async Task Enrollment_InTheRoom_GivesBackTheRemoteSeatHeld()
    {
        var host = HostOf(seats: 1, minimum: 1, participants: 1, Deliveries.Hybrid(onsiteSeats: 1));
        var makeUp = await ProposedAsync(host);
        EnrollmentDomainService.Withdraw(host.Session, Enrolled.Single(), _asked).ShouldBeSuccess();
        Counted(host).Should().Be((0, 0, 1));

        (await EnrollThemAsync(host, [makeUp], _asked)).ShouldBeSuccess();

        Counted(host).Should().Be((1, 0, 0));
        makeUp.Seat.Should().BeNull();
    }

    /// <summary>ADR 0211. A proposal made before places were held has none to give back: the one counted is another guest's.</summary>
    [Fact]
    public async Task Enrollment_BesideAnOldProposalWithoutASeat_GivesNoPlaceBack()
    {
        var host = Host();
        var makeUp = await ProposedAsync(host);
        Without(makeUp, nameof(MakeUp.Seat));

        (await EnrollThemAsync(host, [makeUp], _asked)).ShouldBeSuccess();

        Counted(host).Should().Be((2, 1, 0));
        makeUp.Status.Should().Be(MakeUpStatus.Requested);
        makeUp.SpentProposals.Should().Be(SpentProposals.None);
    }

    /// <summary>ENR-103. The third proposal nobody answers closes the request, and the absence asks for nothing more.</summary>
    [Fact]
    public async Task ThirdProposal_LeftUnanswered_ClosesTheAbsence()
    {
        var host = Host();
        var first = await ProposedAsync(host);
        EnrollmentDomainService.CancelMakeUp(host.Session, first, _asked).ShouldBeSuccess();
        var next = (await RequestAsync(earlier: [first])).ShouldBeSuccess();
        next.SpentProposals.Count.Should().Be(1, "an absence keeps one count over its requests");

        (await ProposeAsync(host, next)).ShouldBeSuccess();
        EnrollmentDomainService.LapseMakeUp(host.Session, next, Deadline).ShouldBeSuccess();
        next.Status.Should().Be(MakeUpStatus.Requested);
        (await ProposeAsync(host, next, Deadline)).ShouldBeSuccess();
        var end = next.ConfirmBy!.Value;
        EnrollmentDomainService.LapseMakeUp(host.Session, next, end).ShouldBeSuccess();

        next.Status.Should().Be(MakeUpStatus.Closed);
        next.EndedAt.Should().Be(end);
        next.SpentProposals.Left.Should().Be(0);
        Day(host).Occupancy.Should().Be(OccurrenceOccupancy.Empty);
        (await RequestAsync(earlier: [first, next])).ShouldContainError(MakeUpErrorCodes.NoProposalLeft);
        EnrollmentDomainService.CancelMakeUp(host.Session, next, end).ShouldContainError(MakeUpErrorCodes.Changed);
    }

    /// <summary>ENR-103. The third class confirmed and missed leaves nothing to ask for, and the request that says so changes nothing.</summary>
    [Fact]
    public async Task ThirdClass_Missed_LeavesNoFurtherRequest()
    {
        var host = Host();
        List<MakeUp> earlier = [];
        for (var refused = 0; refused < 2; refused++)
        {
            var makeUp = (await RequestAsync(earlier: earlier)).ShouldBeSuccess();
            (await ProposeAsync(host, makeUp)).ShouldBeSuccess();
            EnrollmentDomainService.CancelMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
            earlier.Add(makeUp);
        }

        var third = (await RequestAsync(earlier: earlier)).ShouldBeSuccess();
        (await ProposeAsync(host, third)).ShouldBeSuccess();
        (await ConfirmAsync(host, third)).ShouldBeSuccess();

        (await RequestAsync(earlier: [.. earlier, third], hostSheets: [SheetWithoutThem(host, third)], now: Day(host).Schedule.EndsAt))
            .ShouldContainError(MakeUpErrorCodes.NoProposalLeft);

        third.Status.Should().Be(MakeUpStatus.Booked);
        third.SpentProposals.Count.Should().Be(2);
    }

    /// <summary>
    /// ADR 0211. The seats taken in the room and those the guests keep move together, on every path a guest's seat takes.
    /// </summary>
    [Theory]
    [InlineData("Proposed", 2, 1, 0)]
    [InlineData("ProposedRemotely", 1, 0, 1)]
    [InlineData("Confirmed", 2, 1, 0)]
    [InlineData("ConfirmedRemotely", 1, 0, 1)]
    [InlineData("ConfirmedInTheRoomAgain", 2, 1, 0)]
    [InlineData("Declined", 1, 0, 0)]
    [InlineData("GivenUp", 1, 0, 0)]
    [InlineData("GivenUpRemotely", 1, 0, 0)]
    [InlineData("ClosedProposal", 1, 0, 0)]
    [InlineData("ClosedBooking", 1, 0, 0)]
    [InlineData("Moved", 2, 1, 0)]
    [InlineData("MovedTooFar", 1, 0, 0)]
    [InlineData("Lapsed", 1, 0, 0)]
    [InlineData("RefusedAfterTheDeadline", 1, 0, 0)]
    public async Task GuestSeat_OnEveryPath_CountsOnceInTheRoomAndAmongTheGuests(string path, int onsite, int guests, int remote)
    {
        var host = HostOf(seats: path is "ProposedRemotely" ? 1 : 10, minimum: 1, participants: 1,
            Deliveries.Hybrid(onsiteSeats: path is "ProposedRemotely" ? 1 : 10));
        var makeUp = await ProposedAsync(host);
        if (path is "Confirmed" or "GivenUp" or "ClosedBooking" or "Moved" or "MovedTooFar")
        {
            (await ConfirmAsync(host, makeUp)).ShouldBeSuccess();
        }
        else if (path is "ConfirmedRemotely" or "ConfirmedInTheRoomAgain" or "GivenUpRemotely")
        {
            (await ConfirmAsync(host, makeUp, seat: DeliveryChoice.Remote)).ShouldBeSuccess();
        }

        switch (path)
        {
            case "Declined" or "GivenUp" or "GivenUpRemotely":
                EnrollmentDomainService.CancelMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                break;
            case "ClosedProposal" or "ClosedBooking":
                EnrollmentDomainService.CloseMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                break;
            case "Moved" or "MovedTooFar" or "ConfirmedInTheRoomAgain":
                Reschedule(host, daysLater: path is "MovedTooFar" ? 100 : 7, _asked);
                EnrollmentDomainService.MoveMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
                if (path is "ConfirmedInTheRoomAgain")
                {
                    Counted(host).Should().Be((1, 0, 1));
                    (await ConfirmAsync(host, makeUp)).ShouldBeSuccess();
                }

                break;
            case "Lapsed":
                EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, Deadline).ShouldBeSuccess();
                break;
            case "RefusedAfterTheDeadline":
                EnrollmentDomainService.RefuseMakeUp(host.Session, makeUp, Deadline).ShouldBeSuccess();
                break;
            default:
                break;
        }

        Counted(host).Should().Be((onsite, guests, remote));
        host.Session.Occupancy.Onsite.Should().Be(1, "a guest is no participant of the session");
    }

    /// <summary>
    /// ADR 0211. Whatever reaches a lapsed proposal before the settlement leaves the same place and the same request
    /// as if the settlement had come first.
    /// </summary>
    [Theory]
    [InlineData("Moved")]
    [InlineData("MovedTooFar")]
    [InlineData("MovedFromNoDate")]
    [InlineData("WithoutATrainer")]
    [InlineData("WithoutATrainerThenMoved")]
    [InlineData("WithoutATrainerThenCanceled")]
    [InlineData("ClassCanceled")]
    [InlineData("SessionCanceled")]
    [InlineData("NotGiven")]
    [InlineData("ProposedAgain")]
    [InlineData("ProposedElsewhere")]
    [InlineData("RefusedByTheTrainer")]
    [InlineData("TakenBack")]
    [InlineData("Closed")]
    public async Task LapsedPlace_IsGivenBackOnce_WhoeverComesFirst(string next)
    {
        var settledFirst = await AfterTheDeadlineAsync(next, settledFirst: true);
        var settledLast = await AfterTheDeadlineAsync(next, settledFirst: false);

        settledLast.Should().Be(settledFirst);
        settledFirst.Used.Should().Be(next is "MovedFromNoDate" || next.StartsWith("WithoutATrainer", StringComparison.Ordinal) ? 0 : 1);
    }

    /// <summary>WAI-05. A place nobody confirmed goes to the waiting list first.</summary>
    [Fact]
    public async Task LapsedPlace_GoesToTheWaitingListFirst()
    {
        var host = HostOf(seats: 2, minimum: 1, participants: 1);
        var makeUp = await ProposedAsync(host);
        (await EnrollmentDomainService.JoinWaitingListAsync(host.Session, UserId.Generate(), null,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        host.Session.WaitingEntries.Single().ExpiresAt.Should().BeNull("the held place is not free");

        EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, Deadline).ShouldBeSuccess();

        host.Session.WaitingEntries.Single().ExpiresAt.Should().NotBeNull();
    }

    /// <summary>
    /// ENR-101. While a guest keeps a place, neither a higher minimum nor a smaller room may put the minimum out of
    /// reach, and a room that grows is always welcome.
    /// </summary>
    [Fact]
    public async Task HostSession_KeepsItsMinimumReachable_WhileAGuestHoldsAPlace()
    {
        var host = HostOf(seats: 10, minimum: 8, participants: 0);
        await ProposedAsync(host);

        Minimum(10).ShouldContainError(TrainingSessionErrorCodes.GuestsLeaveTooFewSeats);
        Minimum(9).ShouldBeSuccess();
        Room(9).ShouldContainError(TrainingSessionErrorCodes.GuestsLeaveTooFewSeats);
        Elsewhere(9).ShouldContainError(TrainingSessionErrorCodes.GuestsLeaveTooFewSeats);
        Room(12).ShouldBeSuccess();
        Room(10).ShouldBeSuccess();
        Elsewhere(10).ShouldBeSuccess();

        Result Minimum(int count) => host.Session.ChangeMinimumParticipants(MinimumParticipants.Create(count).ShouldBeSuccess());
        Result Room(int seats) => TrainingSessionPlanningDomainService.ChangeDelivery(host.Session, host.Calendar, Deliveries.Onsite(seats), _asked);
        Result Elsewhere(int seats) => TrainingSessionPlanningDomainService.ChangeVenue(host.Session, host.Calendar, Day(host).Id,
            Deliveries.Elsewhere(seats), Deliveries.BurstPipe(), UserId.Generate(), _asked);
    }

    /// <summary>
    /// ENR-101. Guests booked before the minimum was protected may leave too few places already. Another room of the same
    /// size takes nothing more from the minimum, and a smaller one does.
    /// </summary>
    [Theory]
    [InlineData(12, true)]
    [InlineData(11, false)]
    public async Task AnotherRoom_WithTheMinimumOutOfReachAlready_IsRefusedOnlyWhenSmaller(int seats, bool accepted)
    {
        var host = HostOf(seats: 12, minimum: 10, participants: 0);
        await ProposedAsync(host);
        await ProposedAsync(host);
        // Recreate a stored state that no operation reaches any more.
        typeof(TrainingSession).GetProperty(nameof(TrainingSession.MinimumParticipants))!
            .SetValue(host.Session, MinimumParticipants.Create(11).ShouldBeSuccess());

        ExpectOrRefuse(TrainingSessionPlanningDomainService.ChangeVenue(host.Session, host.Calendar, Day(host).Id,
            Deliveries.Elsewhere(seats), Deliveries.BurstPipe(), UserId.Generate(), _asked), accepted, TrainingSessionErrorCodes.GuestsLeaveTooFewSeats);
    }

    /// <summary>The place is held in one session, and giving it back in another is a defect of the caller.</summary>
    [Fact]
    public async Task Release_InAnotherSession_IsADefectOfTheCaller()
    {
        var makeUp = await ProposedAsync(Host());

        var cancel = () => EnrollmentDomainService.CancelMakeUp(Host().Session, makeUp, _asked);

        cancel.Should().Throw<ArgumentException>();
        makeUp.Status.Should().Be(MakeUpStatus.Proposed);
    }

    // The same story twice, told by its outcome: the settlement comes just before what happens next, or never.
    private async Task<(string Status, int Used, DateTimeOffset? ConfirmBy, DateTimeOffset? ReopenedAt, bool Holds, int Here, int GuestsHere, int Elsewhere)>
        AfterTheDeadlineAsync(string next, bool settledFirst)
    {
        // The search for a colleague ends when the class starts, which is then also the time to answer.
        var withoutATrainer = next.StartsWith("WithoutATrainer", StringComparison.Ordinal);
        var host = Host(start: withoutATrainer ? _asked.AddDays(2) : null);
        TrainingSessionPlanningDomainService.PlanOccurrence(host.Session, host.Calendar, TrainingOccurrenceId.Generate(),
            OccurrenceSchedule.Create(_asked.AddDays(40), _asked.AddDays(40).AddHours(3)).ShouldBeSuccess(), _asked).ShouldBeSuccess();
        var elsewhere = Host();
        var makeUp = await ProposedAsync(host);
        var day = Day(host);
        if (next is "MovedFromNoDate")
        {
            TrainingSessionPlanningDomainService.PostponeWithoutDate(host.Session, host.Calendar, day.Id, _asked).ShouldBeSuccess();
        }
        else if (withoutATrainer)
        {
            host.Session.RequestReplacement([day.Id], _asked).ShouldBeSuccess();
        }

        var deadline = makeUp.ConfirmBy!.Value;
        if (settledFirst)
        {
            EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, deadline).ShouldBeSuccess();
        }

        var now = deadline.AddSeconds(30);
        if (withoutATrainer)
        {
            host.Session.ExpireReplacements(now).ShouldBeSuccess();
            day.PostponedAt.Should().Be(now, "the worker calls off the class nobody came to teach");
        }

        var cancellation = SessionCancellation.Create(CancellationCause.Other, UserId.Generate(), now).ShouldBeSuccess();
        switch (next)
        {
            case "WithoutATrainer":
                EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, now).ShouldBeSuccess();
                break;
            case "Moved" or "MovedTooFar" or "MovedFromNoDate" or "WithoutATrainerThenMoved":
                Reschedule(host, next is "MovedTooFar" ? 100 : 7, now);
                EnrollmentDomainService.MoveMakeUp(host.Session, makeUp, now).ShouldBeSuccess();
                break;
            case "ClassCanceled" or "WithoutATrainerThenCanceled":
                TrainingSessionPlanningDomainService.CancelOccurrence(host.Session, host.Calendar, day.Id, cancellation, []).ShouldBeSuccess();
                EnrollmentDomainService.ReopenMakeUp(host.Session, makeUp, now).ShouldBeSuccess();
                break;
            case "SessionCanceled":
                TrainingSessionPlanningDomainService.Cancel(host.Session, host.Calendar, cancellation).ShouldBeSuccess();
                EnrollmentDomainService.ReopenMakeUp(host.Session, makeUp, now).ShouldBeSuccess();
                break;
            case "NotGiven":
                EnrollmentDomainService.ReopenMakeUp(host.Session, makeUp, now).ShouldBeSuccess();
                break;
            case "ProposedAgain" or "ProposedElsewhere":
                EnrollmentDomainService.LapseMakeUp(host.Session, makeUp, now).ShouldBeSuccess();
                (await ProposeAsync(next is "ProposedAgain" ? host : elsewhere, makeUp, now)).ShouldBeSuccess();
                break;
            case "RefusedByTheTrainer":
                EnrollmentDomainService.RefuseMakeUp(host.Session, makeUp, now).ShouldBeSuccess();
                break;
            case "TakenBack":
                EnrollmentDomainService.CancelMakeUp(host.Session, makeUp, now).ShouldBeSuccess();
                break;
            default:
                EnrollmentDomainService.CloseMakeUp(host.Session, makeUp, now).ShouldBeSuccess();
                break;
        }

        // A class called off, alone or with its session, keeps no place for anybody.
        var alive = next is not ("ClassCanceled" or "SessionCanceled" or "WithoutATrainerThenCanceled");

        return (makeUp.Status.Name, makeUp.SpentProposals.Count, makeUp.ConfirmBy, makeUp.ReopenedAt, makeUp.Seat is not null,
            alive ? day.Occupancy.Onsite : 0, alive ? day.Occupancy.OnsiteGuests : 0, Day(elsewhere).Occupancy.Onsite);
    }

    private PlannedSession HostOf(int seats, int minimum, int participants, DeliveryConfiguration? delivery = null,
        DateTimeOffset? closesAt = null)
    {
        var host = Host(delivery: delivery ?? Deliveries.Onsite(seats));
        host.Session.ChangeMinimumParticipants(MinimumParticipants.Create(minimum).ShouldBeSuccess()).ShouldBeSuccess();
        if (closesAt is { } close)
        {
            host.Session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now, close).ShouldBeSuccess(), Moments.Now).ShouldBeSuccess();
        }

        for (var participant = 0; participant < participants; participant++)
        {
            Enrolled.Add(Enroll(host.Session, UserId.Generate()));
        }

        return host;
    }

    private List<Enrollment> Enrolled { get; } = [];

    private DateTimeOffset Close => _asked.AddHours(1);

    // The settlement confirms the session before the two leave. Otherwise they left just before the close, and nothing
    // settled it: a departure after the close would, since the minimum was met then (ADR 0161).
    private void CloseThenLetTwoLeave(PlannedSession host, bool settled)
    {
        if (settled)
        {
            TrainingSessionPlanningDomainService.SettleEnrollment(host.Session, host.Calendar, Close).ShouldBeSuccess();
        }

        foreach (var enrollment in Enrolled.TakeLast(2))
        {
            EnrollmentDomainService.Withdraw(host.Session, enrollment, settled ? Close : Close.AddTicks(-1)).ShouldBeSuccess();
        }

        host.Session.EnrollmentSettled.Should().Be(settled);
    }

    private void FindATrainer(PlannedSession host)
    {
        var colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
        TrainingSessionPlanningDomainService.ProposeReplacement(host.Session, colleague, UserId.Generate(), [Day(host).Id], _asked)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(host.Session, colleague, host.Session.Replacements.Single().Id,
            true, true, new Dictionary<TrainerId, TrainerCalendar> { [host.Calendar.Id] = host.Calendar }, _asked, UserId.Generate())
            .ShouldBeSuccess();
        Day(host).NeedsReplacement.Should().BeFalse();
    }

    private static Task<Result> JoinAsync(PlannedSession host, UserId member)
        => EnrollmentDomainService.JoinWaitingListAsync(
            host.Session, member, null, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now);

    private async Task<Result> EnrollThemAsync(PlannedSession host, IReadOnlyCollection<MakeUp> proposals, DateTimeOffset now,
        WaitingEntryId? offer = null, LateOfferRevision? reviewed = null, (TrainingSession, Enrollment)? original = null,
        IReadOnlyList<MemberAppointment>? appointments = null)
        => (await EnrollmentDomainService.EnrollAsync(host.Session, EnrollmentId.Generate(), _enrollment.Participant, null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), now, offerId: offer, reviewedOffer: reviewed, transferFrom: original,
            appointments: appointments, proposals: proposals)).Match(_ => Result.Success(), Result.Failure);

    private static void Reschedule(PlannedSession host, int daysLater, DateTimeOffset now)
    {
        var day = Day(host);
        var start = day.Schedule.StartsAt.AddDays(daysLater);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(host.Session, host.Calendar, day.Id,
            OccurrenceSchedule.Create(start, start.AddHours(3)).ShouldBeSuccess(), RescheduleReason.Unforeseen, UserId.Generate(), now)
            .ShouldBeSuccess();
    }

    // Recreates a proposal stored before places were held.
    private static void Without(MakeUp makeUp, string property) => typeof(MakeUp).GetProperty(property)!.SetValue(makeUp, null);

    private AttendanceSheet SheetWithoutThem(PlannedSession host, MakeUp makeUp)
    {
        var day = Day(host).Schedule;
        var sheet = AttendanceSheet.Open(host.Session, Day(host).Id, [], day.StartsAt, [makeUp]).ShouldBeSuccess();
        sheet.RecordMark(_enrollment.Id, AttendanceMark.Absent, UserId.Generate(), day.StartsAt).ShouldBeSuccess();
        sheet.Close(day.EndsAt).ShouldBeSuccess();

        return sheet;
    }

    private static (int Onsite, int Guests, int Remote) Counted(PlannedSession host)
        => (Day(host).Occupancy.Onsite, Day(host).Occupancy.OnsiteGuests, Day(host).Occupancy.Remote);

    private static int PlacesLeft(PlannedSession host)
        => host.Session.Delivery!.OnsiteCapacity!.Seats - Day(host).Occupancy.Onsite;
}
