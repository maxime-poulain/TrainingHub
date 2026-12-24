using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Close;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Open;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordMark;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Confirm;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Propose;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Refuse;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// A make-up class asked for, proposed, confirmed and attended, judged on what the participant and the
/// trainer read back (ADR 0200).
/// </summary>
public sealed class MakeUpHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the database.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// ENR-74, ENR-76 to ENR-78, ENR-81. A request goes to the trainer, comes back as a proposal and becomes a place
    /// for that date alone. The absence stays, and the host sheet decides whether it is made up.
    /// </summary>
    [Fact]
    public async Task AMissedClass_IsMadeUpInAnotherSession_AndCountedOnce()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var scene = await _fixture.MissedClassAsync();
        var before = await ReadAsync(scene);
        before.MakeUps.Should().BeEmpty();
        before.MakeUpOpportunities.Should().Equal(new MakeUpOpportunityDto(
            scene.Missed, scene.MissedSchedule.StartsAt, scene.MissedSchedule.StartsAt.AddDays(90)));
        var offered = (await ClassesAsync(scene.Enrollment, scene.Missed))!.Items.Should().ContainSingle().Subject;
        offered.Should().BeEquivalentTo(new { TrainingSessionId = scene.Host, TrainingOccurrenceId = scene.HostClass, Mode = "Hybrid", City = "Brussels" });

        var id = (await RequestAsync(scene, wish: true)).ShouldBeSuccess();

        var asked = (await InboxAsync()).Items.Should().ContainSingle().Subject;
        asked.Should().BeEquivalentTo(new
        {
            Id = id,
            TrainingTitle = "Advanced C#",
            Firstname = "Ada",
            Lastname = "Lovelace",
            Status = "Requested",
            MissedNumber = 1
        });
        asked.Class!.TrainingOccurrenceId.Should().Be(scene.HostClass);
        (await ReadAsync(scene)).MakeUpOpportunities.Should().BeEmpty("the absence already has an open request");

        (await ProposeAsync(id, scene)).ShouldBeSuccess();
        (await MakeUpAsync(scene)).Should().BeEquivalentTo(
            new { Status = "Proposed", ConfirmBy = (DateTimeOffset?)_fixture.Now.AddDays(3), Seat = "Onsite", Access = (object?)null, CanCancel = true, ProposalsLeft = 3 });
        (await HostPlacesAsync(scene)).Should().Be(1, "the place is held until the participant answers");

        (await ConfirmAsync(id, scene)).ShouldBeSuccess();
        var booked = await MakeUpAsync(scene);
        booked.Should().BeEquivalentTo(new { Status = "Booked", Seat = "Onsite", Attended = false, CanCancel = true });
        booked.Access!.Street.Should().NotBeNull("the way in to that class comes with the place");
        var host = (await _fixture.ReadSessionAsync(scene.Host))!;
        host.Occupancy.Total.Should().Be(0, "a guest never counts toward the host session");
        host.Occurrences.Single().Occupancy.Onsite.Should().Be(1);

        _fixture.Now = scene.HostSchedule.StartsAt;
        (await OpenSheetAsync(scene)).ShouldBeSuccess();
        (await SheetAsync(scene)).Entries.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { EnrollmentId = scene.Enrollment, Firstname = "Ada", Lastname = "Lovelace", IsGuest = true, Seat = "Onsite" });
        (await MarkAsync(scene, "Present")).ShouldBeSuccess();
        _fixture.Now = scene.HostSchedule.EndsAt;
        (await CloseSheetAsync(scene)).ShouldBeSuccess();

        var after = await ReadAsync(scene);
        after.MakeUps.Single().Should().BeEquivalentTo(new { Status = "Booked", Attended = true, CanCancel = false, Access = (object?)null });
        after.Participation.Should().BeEquivalentTo(new { Absent = 1, MadeUp = 1 });
        after.MakeUpOpportunities.Should().BeEmpty();
        (await RequestAsync(scene)).ShouldContainError(MakeUpErrorCodes.AlreadyMadeUp);
    }

    /// <summary>
    /// ENR-77, ENR-103. Both reads keep the deadline of a proposal nobody confirmed, which tells it from a request nobody
    /// answered, and count it even before the settlement gives its place back. A refusal leaves no deadline behind, nor
    /// does the next request.
    /// </summary>
    [Theory]
    [InlineData(-1, "Proposed")]
    [InlineData(0, "Requested")]
    [InlineData(1, "Requested")]
    public async Task AProposalNotConfirmedInTime_KeepsItsDeadlineOnBothReads(int ticks, string status)
    {
        var scene = await _fixture.MissedClassAsync();
        var id = (await RequestAsync(scene, wish: true)).ShouldBeSuccess();
        (await MakeUpAsync(scene)).ConfirmBy.Should().BeNull();
        (await InboxAsync()).Items.Single().ConfirmBy.Should().BeNull();
        (await ProposeAsync(id, scene)).ShouldBeSuccess();
        var deadline = _fixture.Now.AddDays(3);
        _fixture.Now = deadline.AddTicks(ticks);

        var left = status == "Proposed" ? 3 : 2;
        var expected = new { Id = id, Status = status, ConfirmBy = (DateTimeOffset?)deadline, Reopened = false, ProposalsLeft = left };
        (await MakeUpAsync(scene)).Should().BeEquivalentTo(expected);
        (await MakeUpAsync(scene)).Seat.Should().Be(status == "Proposed" ? "Onsite" : null);
        (await InboxAsync()).Items.Should().ContainSingle().Which.Should().BeEquivalentTo(expected);

        if (status == "Requested")
        {
            (await RefuseAsync(id)).ShouldBeSuccess();
            (await HostPlacesAsync(scene)).Should().Be(0);
            _fixture.Now = _fixture.Now.AddMinutes(1);
            var renewed = (await RequestAsync(scene)).ShouldBeSuccess();
            (await ReadAsync(scene)).MakeUps.Should().OnlyContain(makeUp => makeUp.ConfirmBy == null);
            (await InboxAsync()).Items.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Id = renewed, ConfirmBy = (DateTimeOffset?)null });
        }
    }

    /// <summary>ENR-100, ENR-103. A trainer who proposes again before the settlement holds one place, not two, and has used one proposal.</summary>
    [Fact]
    public async Task ASecondProposal_ReplacesThePlaceNobodyConfirmed()
    {
        var scene = await _fixture.MissedClassAsync();
        var id = (await RequestAsync(scene)).ShouldBeSuccess();
        (await ProposeAsync(id, scene)).ShouldBeSuccess();
        _fixture.Now = _fixture.Now.AddDays(3);

        (await ProposeAsync(id, scene)).ShouldBeSuccess();

        (await HostPlacesAsync(scene)).Should().Be(1);
        (await MakeUpAsync(scene)).Should().BeEquivalentTo(
            new { Status = "Proposed", ConfirmBy = (DateTimeOffset?)scene.HostSchedule.StartsAt, Seat = "Onsite", ProposalsLeft = 2 });
    }

    /// <summary>ENR-103. After three classes refused, the absence is no longer offered, and asking anyway saves nothing.</summary>
    [Fact]
    public async Task ThreeProposalsRefused_LeaveNothingToAskFor()
    {
        var scene = await _fixture.MissedClassAsync();
        for (var left = 3; left > 0; left--)
        {
            var id = (await RequestAsync(scene)).ShouldBeSuccess();
            (await InboxAsync()).Items.Should().ContainSingle().Which.ProposalsLeft.Should().Be(left);
            (await ProposeAsync(id, scene)).ShouldBeSuccess();
            (await CancelAsync(id)).ShouldBeSuccess();
            _fixture.Now = _fixture.Now.AddMinutes(1);
        }

        var enrollment = await ReadAsync(scene);
        enrollment.MakeUps.Select(makeUp => makeUp.ProposalsLeft).Should().Equal(2, 1, 0);
        enrollment.MakeUpOpportunities.Should().BeEmpty();
        (await RequestAsync(scene, saveFails: new InvalidOperationException("A refusal must not save.")))
            .ShouldContainError(MakeUpErrorCodes.NoProposalLeft);
        (await HostPlacesAsync(scene)).Should().Be(0);
    }

    /// <summary>ENR-82. Missing the make-up as well leaves the absence open for another request.</summary>
    [Fact]
    public async Task AMissedMakeUp_LeavesRoomForAnotherRequest()
    {
        var scene = await _fixture.MissedClassAsync();
        var id = await BookAsync(scene);
        _fixture.Now = scene.HostSchedule.EndsAt;
        (await OpenSheetAsync(scene)).ShouldBeSuccess();
        (await MarkAsync(scene, "Absent")).ShouldBeSuccess();
        (await CloseSheetAsync(scene)).ShouldBeSuccess();

        var enrollment = await ReadAsync(scene);
        enrollment.MakeUps.Single().Should().BeEquivalentTo(new { Status = "Missed", Attended = false, CanCancel = false, ProposalsLeft = 2 });
        enrollment.Participation.Should().BeEquivalentTo(new { Absent = 1, MadeUp = 0 });
        enrollment.MakeUpOpportunities.Should().ContainSingle();

        (await RequestAsync(scene)).ShouldBeSuccess();
        (await _fixture.ReadMakeUpAsync(id))!.Status.Should().Be(MakeUpStatus.Missed);
        (await ReadAsync(scene)).MakeUps.Should().OnlyContain(makeUp => makeUp.ProposalsLeft == 2);
    }

    /// <summary>ENR-79. A place given up is free again, and a refusal or a cancellation leaves the absence open.</summary>
    [Fact]
    public async Task ACancellationOrARefusal_LeavesTheAbsenceOpen()
    {
        var scene = await _fixture.MissedClassAsync();
        var booked = await BookAsync(scene);

        (await CancelAsync(booked)).ShouldBeSuccess();
        (await CancelAsync(booked)).ShouldBeSuccess();

        (await HostPlacesAsync(scene)).Should().Be(0);
        _fixture.Now = _fixture.Now.AddMinutes(1);
        var refused = (await RequestAsync(scene)).ShouldBeSuccess();
        (await RefuseAsync(refused)).ShouldBeSuccess();
        var enrollment = await ReadAsync(scene);
        enrollment.MakeUps.Select(makeUp => (makeUp.Status, makeUp.ProposalsLeft)).Should().Equal(("Canceled", 2), ("Refused", 2));
        enrollment.MakeUpOpportunities.Should().ContainSingle();
        (await InboxAsync()).Items.Should().BeEmpty();
    }

    /// <summary>ENR-74. An absence nobody reported before the class is not offered to be made up, and asking anyway saves nothing.</summary>
    [Fact]
    public async Task AnAbsenceNobodyReported_IsNeitherOfferedNorMadeUp()
    {
        var scene = await _fixture.MissedClassAsync(reported: false);

        (await ReadAsync(scene)).MakeUpOpportunities.Should().BeEmpty();
        (await RequestAsync(scene, saveFails: new InvalidOperationException("A refusal must not save.")))
            .ShouldContainError(MakeUpErrorCodes.AbsenceNotReported);

        var enrollment = await ReadAsync(scene);
        enrollment.MakeUps.Should().BeEmpty();
        enrollment.Participation.Should().BeEquivalentTo(new { Absent = 1, MadeUp = 0 });
    }

    /// <summary>Every refusal, foreign caller and lost race leaves the make-up and the host session as they were.</summary>
    [Fact]
    public async Task ARefusal_NeverReachesTheSave()
    {
        var saves = new InvalidOperationException("A refusal must not save.");
        var conflict = new ConcurrencyConflictException("Changed.", saves);
        var scene = await _fixture.MissedClassAsync();
        (await RequestAsync(scene, saveFails: conflict)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await RequestAsync(scene, saveFails: new UniqueConstraintViolationException("Taken.", saves))).ShouldContainError(MakeUpErrorCodes.AlreadyOpen);
        (await RequestAsync(scene with { Missed = Guid.NewGuid() }, saveFails: saves)).ShouldContainError(ErrorCodes.NotFound);
        (await RequestAsync(scene with { Host = Guid.NewGuid() }, wish: true, saveFails: saves)).ShouldContainError(ErrorCodes.NotFound);
        var id = (await RequestAsync(scene)).ShouldBeSuccess();

        (await RequestAsync(scene, saveFails: saves)).ShouldContainError(MakeUpErrorCodes.AlreadyOpen);
        (await ConfirmAsync(id, scene, saveFails: saves)).ShouldContainError(MakeUpErrorCodes.Changed);
        (await ProposeAsync(id, scene with { Host = scene.Session }, saves)).ShouldContainError(ErrorCodes.NotFound);
        (await ProposeAsync(Guid.NewGuid(), scene, saves)).ShouldContainError(ErrorCodes.NotFound);
        (await ProposeAsync(id, scene, conflict)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await RefuseAsync(id, conflict)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        _fixture.SignInAsAnotherTrainer();
        (await RefuseAsync(id, saves)).ShouldContainError(ErrorCodes.NotFound);
        (await ProposeAsync(id, scene, saves)).ShouldContainError(ErrorCodes.NotFound);
        (await InboxAsync()).Items.Should().BeEmpty();
        (await _fixture.ReadMakeUpAsync(id))!.Status.Should().Be(MakeUpStatus.Requested);
    }

    /// <summary>A lost race for the place, an unknown seat and another member's proposal leave the one place held.</summary>
    [Fact]
    public async Task ARefusedConfirmation_LeavesThePlaceHeld()
    {
        var saves = new InvalidOperationException("A refusal must not save.");
        var conflict = new ConcurrencyConflictException("Changed.", saves);
        var scene = await _fixture.MissedClassAsync();
        var id = (await RequestAsync(scene)).ShouldBeSuccess();
        (await ProposeAsync(id, scene)).ShouldBeSuccess();

        (await ConfirmAsync(id, scene, "Balcony", saves)).ShouldBeFailure();
        (await ConfirmAsync(id, scene, saveFails: conflict)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await CancelAsync(id, conflict)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        _fixture.SignInAsAnotherMember();
        (await ConfirmAsync(id, scene, saveFails: saves)).ShouldContainError(ErrorCodes.NotFound);
        (await CancelAsync(id, saves)).ShouldContainError(ErrorCodes.NotFound);
        (await RequestAsync(scene, saveFails: saves)).ShouldContainError(ErrorCodes.NotFound);
        (await ClassesAsync(scene.Enrollment, scene.Missed)).Should().BeNull();

        (await _fixture.ReadMakeUpAsync(id))!.Status.Should().Be(MakeUpStatus.Proposed);
        (await HostPlacesAsync(scene)).Should().Be(1);
    }

    /// <summary>
    /// ENR-103. A participant who enrolls in the session that holds a place for them does not compete with themselves:
    /// the proposal goes back to the trainer in the same save and uses none of the three.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public async Task Enrolling_WhereAPlaceIsHeldForThem_TakesTheSeatInItsPlace(int seats)
    {
        var scene = await _fixture.MissedClassAsync(seats);
        var id = (await RequestAsync(scene)).ShouldBeSuccess();
        (await ProposeAsync(id, scene)).ShouldBeSuccess();

        (await EnrollAsync(scene)).ShouldBeSuccess();

        (await HostPlacesAsync(scene)).Should().Be(1);
        (await MakeUpAsync(scene)).Should().BeEquivalentTo(
            new { Status = "Requested", Reopened = true, Seat = (string?)null, ConfirmBy = (DateTimeOffset?)null, ProposalsLeft = 3 });
        (await InboxAsync()).Items.Should().ContainSingle().Which.Reopened.Should().BeTrue();
    }

    /// <summary>ENR-103. An enrollment refused, or that lost its race, leaves the proposal and its place as they were.</summary>
    [Fact]
    public async Task ARefusedEnrollment_LeavesTheProposalAndItsPlace()
    {
        var saves = new InvalidOperationException("A refusal must not save.");
        var scene = await _fixture.MissedClassAsync(1);
        var id = (await RequestAsync(scene)).ShouldBeSuccess();
        (await ProposeAsync(id, scene)).ShouldBeSuccess();

        (await EnrollAsync(scene, new ConcurrencyConflictException("Changed.", saves))).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        _fixture.StatePrerequisites(scene.Training, "Know the basics.");
        (await EnrollAsync(scene, saves)).ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        _fixture.SignInAsAnotherMember();
        (await EnrollAsync(scene, saves)).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);

        (await _fixture.ReadMakeUpAsync(id)).Should().BeEquivalentTo(
            new { Status = MakeUpStatus.Proposed, Seat = DeliveryChoice.Onsite, SpentProposals = SpentProposals.None });
        (await HostPlacesAsync(scene)).Should().Be(1);
    }

    /// <summary>A place already confirmed is a commitment like any other, so the same class cannot be taken twice.</summary>
    [Fact]
    public async Task Enrolling_WhereTheirPlaceIsConfirmed_IsRefused()
    {
        var scene = await _fixture.MissedClassAsync();
        var id = await BookAsync(scene);

        (await EnrollAsync(scene, new InvalidOperationException("A refusal must not save.")))
            .ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);

        (await _fixture.ReadMakeUpAsync(id))!.Status.Should().Be(MakeUpStatus.Booked);
        (await HostPlacesAsync(scene)).Should().Be(1);
    }

    /// <summary>Somebody else who enrolls takes a place of their own.</summary>
    [Fact]
    public async Task EnrollingBesideAnotherMembersProposal_LeavesItAlone()
    {
        var scene = await _fixture.MissedClassAsync();
        var id = (await RequestAsync(scene)).ShouldBeSuccess();
        (await ProposeAsync(id, scene)).ShouldBeSuccess();
        _fixture.SignInAsAnotherMember();

        (await EnrollAsync(scene)).ShouldBeSuccess();

        (await _fixture.ReadMakeUpAsync(id))!.Status.Should().Be(MakeUpStatus.Proposed);
        (await HostPlacesAsync(scene)).Should().Be(2);
    }

    /// <summary>ENR-103. A place held in one session says nothing about an enrollment in another, which leaves it alone.</summary>
    [Fact]
    public async Task EnrollingInAnotherSession_LeavesTheProposalAlone()
    {
        var scene = await _fixture.MissedClassAsync();
        var id = (await RequestAsync(scene)).ShouldBeSuccess();
        (await ProposeAsync(id, scene)).ShouldBeSuccess();
        var elsewhere = await _fixture.AnotherHostAsync(scene);

        (await EnrollAsync(elsewhere)).ShouldBeSuccess();

        (await _fixture.ReadMakeUpAsync(id))!.Status.Should().Be(MakeUpStatus.Proposed);
        (await HostPlacesAsync(scene)).Should().Be(1);
        (await HostPlacesAsync(elsewhere)).Should().Be(1);
    }

    /// <summary>
    /// ENR-100. A class that holds a make-up place for a participant, proposed or confirmed, is not proposed to them for a
    /// second absence. Nothing changes, and it may be proposed once the first place is given back.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AClassThatAlreadyHoldsTheirPlace_IsNotProposedForAnotherAbsence(bool confirmed)
    {
        var first = await _fixture.MissedClassAsync();
        var second = await _fixture.MissTheNextClassAsync(first);
        var host = await _fixture.AnotherHostAsync(first);
        second = second with { Host = host.Host, HostClass = host.HostClass, HostSchedule = host.HostSchedule };
        var held = confirmed ? await BookAsync(host) : (await RequestAsync(host)).ShouldBeSuccess();
        if (!confirmed)
        {
            (await ProposeAsync(held, host)).ShouldBeSuccess();
        }

        var id = (await RequestAsync(second)).ShouldBeSuccess();

        (await ProposeAsync(id, second, new InvalidOperationException("A refusal must not save.")))
            .ShouldContainError(MakeUpErrorCodes.PlaceAlreadyHeld);

        (await HostPlacesAsync(host)).Should().Be(1);
        (await _fixture.ReadMakeUpAsync(id))!.Status.Should().Be(MakeUpStatus.Requested);
        (await CancelAsync(held)).ShouldBeSuccess();
        (await ProposeAsync(id, second)).ShouldBeSuccess();
        (await HostPlacesAsync(host)).Should().Be(1);
    }

    /// <summary>
    /// ENR-103. The third proposal nobody answers closes the request for everybody from its deadline on, before the
    /// settlement writes it: both reads say so, and asking again or answering as the trainer is told why.
    /// </summary>
    [Fact]
    public async Task TheThirdSilence_ClosesTheRequest_BeforeTheSettlement()
    {
        var saves = new InvalidOperationException("A refusal must not save.");
        var scene = await _fixture.MissedClassAsync();
        for (var refused = 0; refused < 2; refused++)
        {
            var earlier = (await RequestAsync(scene)).ShouldBeSuccess();
            (await ProposeAsync(earlier, scene)).ShouldBeSuccess();
            (await CancelAsync(earlier)).ShouldBeSuccess();
            _fixture.Now = _fixture.Now.AddMinutes(1);
        }

        var id = (await RequestAsync(scene)).ShouldBeSuccess();
        (await ProposeAsync(id, scene)).ShouldBeSuccess();
        _fixture.Now = _fixture.Now.AddDays(3);

        (await ReadAsync(scene)).MakeUps[^1].Should().BeEquivalentTo(
            new { Id = id, Status = "Closed", Seat = (string?)null, ProposalsLeft = 0, CanCancel = false });
        (await InboxAsync()).Items.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Id = id, Status = "Closed", ProposalsLeft = 0 });
        (await RequestAsync(scene, saveFails: saves)).ShouldContainError(MakeUpErrorCodes.NoProposalLeft);
        (await RefuseAsync(id, saves)).ShouldContainError(MakeUpErrorCodes.NoProposalLeft);
        (await ProposeAsync(id, scene, saves)).ShouldContainError(MakeUpErrorCodes.NoProposalLeft);
        (await _fixture.ReadMakeUpAsync(id))!.Status.Should().Be(MakeUpStatus.Proposed, "the settlement has not come yet");
    }

    /// <summary>
    /// ENR-101, ENR-104. A room whose guests would leave too few places for the minimum, a room already full, and a session
    /// whose enrollment has not opened each refuse the proposal for their own reason. Nothing is saved and nothing is used.
    /// </summary>
    [Theory]
    [InlineData("TrainingSession.GuestsLeaveTooFewSeats", 0, -7)]
    [InlineData("TrainingSession.SeatsExhausted", 2, -7)]
    [InlineData("TrainingSession.EnrollmentNotOpen", 0, 40)]
    public async Task AClassThatCannotTakeAGuest_IsNotProposed(string code, int enrolled, int opensInDays)
    {
        var scene = await _fixture.MissedClassAsync();
        var host = await _fixture.AnotherHostAsync(scene, Deliveries.Onsite(seats: 2), opensInDays);
        var id = (await RequestAsync(host)).ShouldBeSuccess();
        for (var member = 0; member < enrolled; member++)
        {
            _fixture.SignInAsAnotherMember();
            (await EnrollAsync(host)).ShouldBeSuccess();
        }

        (await ProposeAsync(id, host, new InvalidOperationException("A refusal must not save.")))
            .ShouldBeFailure().Should().ContainSingle().Which.ErrorCode.Value.Should().Be(code);

        (await HostPlacesAsync(host)).Should().Be(enrolled);
        (await _fixture.ReadMakeUpAsync(id)).Should().BeEquivalentTo(
            new { Status = MakeUpStatus.Requested, Seat = (DeliveryChoice?)null, SpentProposals = SpentProposals.None });
    }

    /// <summary>ENR-102. When the room of a hybrid session is full on that date, the proposal holds a remote seat, and the trainer reads it.</summary>
    [Fact]
    public async Task AFullRoomOfAHybridSession_HoldsARemoteSeat()
    {
        var scene = await _fixture.MissedClassAsync(1);
        var id = (await RequestAsync(scene)).ShouldBeSuccess();
        _fixture.SignInAsAnotherMember();
        (await EnrollAsync(scene)).ShouldBeSuccess();

        (await ProposeAsync(id, scene)).ShouldBeSuccess();

        (await _fixture.ReadMakeUpAsync(id))!.Seat.Should().Be(DeliveryChoice.Remote);
        (await InboxAsync()).Items.Should().ContainSingle().Which.Seat.Should().Be("Remote");
        (await _fixture.ReadSessionAsync(scene.Host))!.Occurrences.Single().Occupancy.Should().BeEquivalentTo(
            new { Onsite = 1, Remote = 1, OnsiteGuests = 0 });
    }

    private async Task<int> HostPlacesAsync(MakeUpScene scene)
        => (await _fixture.ReadSessionAsync(scene.Host))!.Occurrences.Single().Occupancy.Total;

    private async Task<Guid> BookAsync(MakeUpScene scene)
    {
        var id = (await RequestAsync(scene)).ShouldBeSuccess();
        (await ProposeAsync(id, scene)).ShouldBeSuccess();
        (await ConfirmAsync(id, scene)).ShouldBeSuccess();

        return id;
    }

    private static MakeUpRequest Asked(MakeUpScene scene, bool wish)
        => new(scene.Enrollment, scene.Missed, wish ? new MakeUpClassRequest(scene.Host, scene.HostClass) : null);

    private async Task<MakeUpDto> MakeUpAsync(MakeUpScene scene) => (await ReadAsync(scene)).MakeUps.Single();

    private async Task<Result<Guid>> RequestAsync(MakeUpScene scene, bool wish = false, Exception? saveFails = null)
    {
        var id = Guid.NewGuid();

        return (await _fixture.SendAsync(new RequestMakeUpCommand(id, Asked(scene, wish)), saveFails))
            .Match(() => Result<Guid>.Success(id), Result<Guid>.Failure);
    }

    private Task<Result> ProposeAsync(Guid id, MakeUpScene scene, Exception? saveFails = null)
        => _fixture.SendAsync(new ProposeMakeUpCommand(id, new MakeUpClassRequest(scene.Host, scene.HostClass)), saveFails);

    private Task<Result> RefuseAsync(Guid id, Exception? saveFails = null)
        => _fixture.SendAsync(new RefuseMakeUpCommand(id), saveFails);

    private Task<Result> EnrollAsync(MakeUpScene scene, Exception? saveFails = null)
        => _fixture.SendAsync(new EnrollInTrainingSessionCommand { TrainingSessionId = scene.Host, Seat = "Onsite" }, saveFails);

    private Task<Result> ConfirmAsync(Guid id, MakeUpScene scene, string seat = "Onsite", Exception? saveFails = null)
        => _fixture.SendAsync(new ConfirmMakeUpCommand(id, new MakeUpConfirmationRequest(scene.HostSchedule.StartsAt, seat, null)), saveFails);

    private Task<Result> CancelAsync(Guid id, Exception? saveFails = null)
        => _fixture.SendAsync(new CancelMakeUpCommand(id), saveFails);

    private Task<PagedResult<MakeUpClassDto>?> ClassesAsync(Guid enrollment, Guid missed) => _fixture.GetMakeUpClassesAsync(enrollment, missed);

    private Task<PagedResult<MakeUpRequestDto>> InboxAsync() => _fixture.GetMakeUpRequestsAsync();

    private Task<Result> OpenSheetAsync(MakeUpScene scene)
        => _fixture.SendAsync(new OpenAttendanceSheetCommand { TrainingSessionId = scene.Host, TrainingOccurrenceId = scene.HostClass });

    private Task<Result> MarkAsync(MakeUpScene scene, string mark)
        => _fixture.SendAsync(new RecordAttendanceMarkCommand
        {
            TrainingSessionId = scene.Host,
            TrainingOccurrenceId = scene.HostClass,
            EnrollmentId = scene.Enrollment,
            Mark = mark
        });

    private Task<Result> CloseSheetAsync(MakeUpScene scene)
        => _fixture.SendAsync(new CloseAttendanceSheetCommand { TrainingSessionId = scene.Host, TrainingOccurrenceId = scene.HostClass });

    private async Task<AttendanceSheetDto> SheetAsync(MakeUpScene scene)
        => (await _fixture.GetAttendanceSheetAsync(scene.Host, scene.HostClass))!;

    private async Task<EnrollmentDto> ReadAsync(MakeUpScene scene) => (await _fixture.GetEnrollmentAsync(scene.Enrollment))!;
}
