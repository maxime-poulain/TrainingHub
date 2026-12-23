using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Close;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Open;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordMark;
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
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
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
            new { Status = "Proposed", ConfirmBy = (DateTimeOffset?)_fixture.Now.AddHours(24), Access = (object?)null, CanCancel = true });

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
    /// ENR-77. Both reads keep the deadline of a proposal nobody confirmed, which tells it from a request nobody
    /// answered. A refusal leaves no deadline behind, nor does the next request.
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
        var deadline = _fixture.Now.AddHours(24);
        _fixture.Now = deadline.AddTicks(ticks);

        var expected = new { Id = id, Status = status, ConfirmBy = (DateTimeOffset?)deadline, Reopened = false };
        (await MakeUpAsync(scene)).Should().BeEquivalentTo(expected);
        (await InboxAsync()).Items.Should().ContainSingle().Which.Should().BeEquivalentTo(expected);

        if (status == "Requested")
        {
            (await RefuseAsync(id)).ShouldBeSuccess();
            _fixture.Now = _fixture.Now.AddMinutes(1);
            var renewed = (await RequestAsync(scene)).ShouldBeSuccess();
            (await ReadAsync(scene)).MakeUps.Should().OnlyContain(makeUp => makeUp.ConfirmBy == null);
            (await InboxAsync()).Items.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Id = renewed, ConfirmBy = (DateTimeOffset?)null });
        }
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
        enrollment.MakeUps.Single().Should().BeEquivalentTo(new { Status = "Missed", Attended = false, CanCancel = false });
        enrollment.Participation.Should().BeEquivalentTo(new { Absent = 1, MadeUp = 0 });
        enrollment.MakeUpOpportunities.Should().ContainSingle();

        (await RequestAsync(scene)).ShouldBeSuccess();
        (await _fixture.ReadMakeUpAsync(id))!.Status.Should().Be(MakeUpStatus.Missed);
    }

    /// <summary>ENR-79. A place given up is free again, and a refusal or a cancellation leaves the absence open.</summary>
    [Fact]
    public async Task ACancellationOrARefusal_LeavesTheAbsenceOpen()
    {
        var scene = await _fixture.MissedClassAsync();
        var booked = await BookAsync(scene);

        (await CancelAsync(booked)).ShouldBeSuccess();
        (await CancelAsync(booked)).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(scene.Host))!.Occurrences.Single().Occupancy.Total.Should().Be(0);
        _fixture.Now = _fixture.Now.AddMinutes(1);
        var refused = (await RequestAsync(scene)).ShouldBeSuccess();
        (await RefuseAsync(refused)).ShouldBeSuccess();
        var enrollment = await ReadAsync(scene);
        enrollment.MakeUps.Select(makeUp => makeUp.Status).Should().Equal("Canceled", "Refused");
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

    /// <summary>A lost race for the place, an unknown seat and another member's proposal change nothing.</summary>
    [Fact]
    public async Task ARefusedConfirmation_TakesNoPlace()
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
        (await _fixture.ReadSessionAsync(scene.Host))!.Occurrences.Single().Occupancy.Total.Should().Be(0);
    }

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
