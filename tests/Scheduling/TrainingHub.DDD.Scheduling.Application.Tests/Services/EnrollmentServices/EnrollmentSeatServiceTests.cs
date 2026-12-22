using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.EnrollmentServices;

/// <summary>
/// A participant changing the seat they hold for one day through
/// <see cref="EnrollmentApplicationService"/>, and what every read then says of it, each judged on
/// what a second session reads back (ADR 0142).
/// </summary>
public sealed class EnrollmentSeatServiceTests : IAsyncLifetime
{
    private TrainingSessionServiceTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionServiceTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// A change moves the seat of its day alone: the day's counts follow, the seat enrolled in
    /// stays, and the participant reads each day's seat, the change and both ways in.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ForOneDay_MovesThatDaysSeat_AndTheParticipantReadsIt()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        var days = await DaysAsync(session.Id);

        (await ChangeSeatAsync(enrollmentId, days[0], "Remote")).ShouldBeSuccess();

        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        var read = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollmentId))).ShouldBeSuccess();
        foreach (var enrollment in new[] { page.Items.Single(), read })
        {
            enrollment.Seat.Should().Be("Onsite");
            enrollment.SeatChanges.Should().ContainSingle().Which.Should().BeEquivalentTo(new EnrollmentSeatChangeDto
            {
                TrainingOccurrenceId = days[0],
                PreviousSeat = "Onsite",
                NewSeat = "Remote",
                ChangedAt = Moments.Now
            });
            enrollment.Session!.Occurrences.Select(day => day.Seat).Should().Equal("Remote", "Onsite");
            enrollment.Session.Occurrences.Should().OnlyContain(day => day.SeatChangesUntil == day.StartsAt.AddHours(-48));
            enrollment.Session.Access!.Street.Should().Be("Rue de la Loi 16");
            enrollment.Session.Access.RemoteUrl.Should().Be("https://meet.example.com/session");
        }
    }

    /// <summary>
    /// The seat held for a day postponed without a new date gives no way in: a participant in the
    /// room one day and in the remote room the other reads only the way into the day that kept its
    /// date, on both reads (ENR-52, ENR-34, #310).
    /// </summary>
    /// <param name="postponeTheRemoteDay">Whether the postponed day is the one followed remotely, or the one in the room.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APostponedDay_GivesNoWayIn_ThroughTheSeatHeldForIt(bool postponeTheRemoteDay)
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        var days = await DaysAsync(session.Id);
        (await ChangeSeatAsync(enrollmentId, days[1], "Remote")).ShouldBeSuccess();

        await _fixture.PostponeWithoutDateAsync(session.Id, postponeTheRemoteDay ? days[1] : days[0]);

        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        var read = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollmentId))).ShouldBeSuccess();
        foreach (var enrollment in new[] { page.Items.Single(), read })
        {
            enrollment.IsActive.Should().BeTrue();
            enrollment.AwaitsNewDates.Should().BeFalse();
            enrollment.Session!.Occurrences.Select(day => day.Seat).Should().Equal("Onsite", "Remote");
            enrollment.Session.Access!.Street.Should().Be(postponeTheRemoteDay ? "Rue de la Loi 16" : null);
            enrollment.Session.Access.RemoteUrl.Should().Be(postponeTheRemoteDay ? null : "https://meet.example.com/session");
        }
    }

    /// <summary>
    /// The trainer reads the seats taken day by day, and the roster names the days a participant
    /// follows from another seat than the one they enrolled in.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ForOneDay_IsCountedOnThatDay_AndNamedOnTheRoster()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        var days = await DaysAsync(session.Id);

        (await ChangeSeatAsync(enrollmentId, days[1], "Remote")).ShouldBeSuccess();

        var read = await _fixture.ReadBackAsync(session.Id);
        read.Occurrences.Select(day => (day.OnsiteSeatsTaken, day.RemoteSeatsTaken)).Should().Equal((1, 0), (0, 1));
        var roster = (await _fixture.RunAsync(service => service.GetParticipantsAsync(session.Id, new PageRequest()))).ShouldBeSuccess();
        var participant = roster.Items.Should().ContainSingle().Which;
        participant.Seat.Should().Be("Onsite");
        participant.ChangedSeats.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ParticipantSeatDto { TrainingOccurrenceId = days[1], Seat = "Remote" });
    }

    /// <summary>
    /// The room's seats on offer are those of its fullest day: a seat given back for one day frees
    /// none while another day still holds it.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ToTheRemoteRoom_FreesASeatOnOffer_OnceEveryDayGaveItBack()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        var days = await DaysAsync(session.Id);

        (await ChangeSeatAsync(enrollmentId, days[0], "Remote")).ShouldBeSuccess();
        var afterOneDay = await SeatsLeftAsync(session.TrainingId);
        (await ChangeSeatAsync(enrollmentId, days[1], "Remote")).ShouldBeSuccess();
        var afterBothDays = await SeatsLeftAsync(session.TrainingId);

        afterOneDay.Should().Be(11);
        afterBothDays.Should().Be(12);
    }

    /// <summary>
    /// A room full on a day refuses a change to it for that day, and takes it for a day it has a
    /// seat left on.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ToARoomFullThatDay_IsRefused_AndTakenForADayWithASeatLeft()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync(onsiteCapacity: 1);
        var days = await DaysAsync(session.Id);
        var inTheRoom = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        (await ChangeSeatAsync(inTheRoom, days[1], "Remote")).ShouldBeSuccess();
        _fixture.SignInAsAnotherMember();
        var remote = (await EnrollAsync(session.Id, "Remote")).ShouldBeSuccess();

        var refusalResult = await ChangeSeatAsync(remote, days[0], "Onsite");
        var result = await ChangeSeatAsync(remote, days[1], "Onsite");

        refusalResult.ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        result.ShouldBeSuccess();
        (await _fixture.ReadEnrollmentAsync(remote))!.SeatChanges.Should().ContainSingle();
    }

    /// <summary>The seat already held is no change: nothing is refused and nothing is written.</summary>
    [Fact]
    public async Task ChangeSeat_ToTheSeatAlreadyHeld_WritesNothing()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        var days = await DaysAsync(session.Id);

        var result = await _fixture.RunAsMemberAsync(
            service => service.ChangeSeatAsync(enrollmentId, days[0], new EnrollmentSeatRequest { Seat = "Onsite" }),
            saveFails: new InvalidOperationException("The same seat should not require a commit."));

        result.ShouldBeSuccess();
        (await _fixture.ReadEnrollmentAsync(enrollmentId))!.SeatChanges.Should().BeEmpty();
    }

    /// <summary>
    /// Less than forty-eight hours before a day, its seat no longer changes; a later day's still does.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_LessThanFortyEightHoursBeforeTheDay_IsRefused_AndTakenForALaterDay()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        var days = await DaysAsync(session.Id);
        var firstDay = (await _fixture.ReadBackAsync(session.Id)).Occurrences[0].StartsAt;
        _fixture.Now = firstDay.AddHours(-47);

        var refusalResult = await ChangeSeatAsync(enrollmentId, days[0], "Remote");
        var result = await ChangeSeatAsync(enrollmentId, days[1], "Remote");

        refusalResult.ShouldContainError(TrainingSessionErrorCodes.SeatChangeTooLate);
        result.ShouldBeSuccess();
    }

    /// <summary>A seat the domain does not know is refused before anything is read.</summary>
    [Fact]
    public async Task ChangeSeat_ToAnUnknownSeat_IsRefused()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();

        var result = await ChangeSeatAsync(enrollmentId, (await DaysAsync(session.Id))[0], "Balcony");

        result.ShouldContainError(TrainingSessionErrorCodes.UnknownSeat);
    }

    /// <summary>A day the session does not have is refused.</summary>
    [Fact]
    public async Task ChangeSeat_ForADayTheSessionDoesNotHave_IsRefused()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();

        var result = await ChangeSeatAsync(enrollmentId, Guid.NewGuid(), "Remote");

        result.ShouldContainError(TrainingSessionErrorCodes.UnknownOccurrence);
    }

    /// <summary>An enrollment that holds no seat any more has none to change.</summary>
    [Fact]
    public async Task ChangeSeat_OfAWithdrawnEnrollment_IsRefused()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrollmentId))).ShouldBeSuccess();

        var result = await ChangeSeatAsync(enrollmentId, (await DaysAsync(session.Id))[0], "Remote");

        result.ShouldContainError(EnrollmentErrorCodes.NotActive);
    }

    /// <summary>Somebody else's enrollment answers what one that does not exist does.</summary>
    [Fact]
    public async Task ChangeSeat_OfSomebodyElsesEnrollment_IsNotFound()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        var days = await DaysAsync(session.Id);
        _fixture.SignInAsAnotherMember();

        var result = await ChangeSeatAsync(enrollmentId, days[0], "Remote");

        result.ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadEnrollmentAsync(enrollmentId))!.SeatChanges.Should().BeEmpty();
    }

    /// <summary>
    /// A completed session takes no change of seat and no withdrawal, and says why itself: it is
    /// completed, not canceled (ADR 0145).
    /// </summary>
    [Fact]
    public async Task ChangeSeatOrWithdraw_InACompletedSession_IsRefusedAsCompleted()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        var days = await DaysAsync(session.Id);
        await _fixture.CompleteAsync(session.Id);

        var changeSeatResult = await ChangeSeatAsync(enrollmentId, days[0], "Remote");
        var withdrawalResult = await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrollmentId));

        changeSeatResult.ShouldContainError(TrainingSessionErrorCodes.Completed);
        withdrawalResult.ShouldContainError(TrainingSessionErrorCodes.Completed);
        (await _fixture.ReadEnrollmentAsync(enrollmentId))!.Status.Should().Be(EnrollmentStatus.Confirmed);
    }

    /// <summary>
    /// A canceled session takes no change of seat and no withdrawal, and says so itself, whatever
    /// its cancellation did to the enrollment (ADR 0135, ENR-40).
    /// </summary>
    [Fact]
    public async Task ChangeSeatOrWithdraw_InACanceledSession_IsRefusedAsCanceled()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        var days = await DaysAsync(session.Id);
        (await _fixture.RunAsync(service => service.CancelAsync(
            session.Id, new TrainingSessionCancellationRequest { Cause = "VenueUnavailable" }))).ShouldBeSuccess();

        var changeSeatResult = await ChangeSeatAsync(enrollmentId, days[0], "Remote");
        var withdrawalResult = await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrollmentId));

        changeSeatResult.ShouldContainError(TrainingSessionErrorCodes.Canceled);
        withdrawalResult.ShouldContainError(TrainingSessionErrorCodes.Canceled);
    }

    /// <summary>
    /// A race lost to another request on the session answers a conflict to read again, never an error.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_LosingTheRaceForTheRoom_AnswersAConflict()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Remote")).ShouldBeSuccess();
        var days = await DaysAsync(session.Id);

        var result = await _fixture.RunAsMemberAsync(
            service => service.ChangeSeatAsync(enrollmentId, days[0], new EnrollmentSeatRequest { Seat = "Onsite" }),
            saveFails: new ConcurrencyConflictException("The session changed.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    private Task<Result<Guid>> EnrollAsync(Guid trainingSessionId, string seat)
        => _fixture.RunAsMemberAsync(service => service.EnrollAsync(
            new EnrollmentRequest { TrainingSessionId = trainingSessionId, Seat = seat }));

    private Task<Result> ChangeSeatAsync(Guid enrollmentId, Guid trainingOccurrenceId, string seat)
        => _fixture.RunAsMemberAsync(service => service.ChangeSeatAsync(
            enrollmentId, trainingOccurrenceId, new EnrollmentSeatRequest { Seat = seat }));

    // The session's days in the order they are held, as the trainer reads them.
    private async Task<Guid[]> DaysAsync(Guid trainingSessionId)
        => [.. (await _fixture.ReadBackAsync(trainingSessionId)).Occurrences.Select(day => day.Id)];

    private async Task<int?> SeatsLeftAsync(Guid trainingId)
        => (await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(trainingId, new PageRequest())))
            .Items.Single().OnsiteSeatsLeft;

    /// <summary>The assigned trainer sees a declaration, but cannot read or decide a request.</summary>
    [Fact]
    public async Task AbsenceReviewBelongsToAdministration()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollmentId = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        var day = (await DaysAsync(session.Id))[0];
        (await _fixture.RunAsMemberAsync(service => service.ReportAbsenceAsync(enrollmentId, day,
            new ReportAbsenceRequest(true)))).ShouldBeSuccess();

        var reports = await _fixture.RunAttendanceAsync(service => service.GetAbsenceReportsAsync(session.Id, day, new PageRequest()));
        var report = reports!.Items.Should().ContainSingle().Which;
        report.AbsenceStatus.Should().Be("Reported");
        report.CanReview.Should().BeFalse();
        var review = new ReviewAbsenceRequest(false, report.ReportedAt);
        (await _fixture.RunAttendanceAsync(service => service.ReviewAbsenceAsync(session.Id, day, enrollmentId, review)))
            .ShouldContainError(ErrorCodes.NotFound);

        _fixture.ActingForCenter = true;
        var page = await _fixture.RunAttendanceAsync(service => service.GetPendingAbsencesAsync(new PageRequest()));
        page.Items.Should().ContainSingle().Which.EnrollmentId.Should().Be(enrollmentId);
        (await _fixture.RunAttendanceAsync(service => service.ReviewAbsenceAsync(session.Id, day, enrollmentId, review)))
            .ShouldBeSuccess();
        _fixture.ActingForCenter = false;

        var detail = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollmentId))).ShouldBeSuccess();
        detail.Session!.Occurrences.Single(item => item.Id == day).AbsenceStatus.Should().Be("Rejected");
        _fixture.SignInAsAnotherMember();
        (await _fixture.RunAsMemberAsync(service => service.RetractAbsenceAsync(enrollmentId, day)))
            .ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>Reports recorded in the same instant occupy distinct, stable pages.</summary>
    [Fact]
    public async Task AbsenceReportsBreakTiesByEnrollmentBeforePaging()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var day = (await DaysAsync(session.Id))[0];
        var ids = new List<Guid>();
        for (var index = 0; index < 2; index++)
        {
            _fixture.SignInAsAnotherMember();
            var id = (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
            (await _fixture.RunAsMemberAsync(service => service.ReportAbsenceAsync(
                id, day, new ReportAbsenceRequest(false)))).ShouldBeSuccess();
            ids.Add(id);
        }

        ids.Sort();
        for (var number = 1; number <= 2; number++)
        {
            var paging = new PageRequest { Page = number, PageSize = 1 };
            var reports = await _fixture.RunAttendanceAsync(service => service.GetAbsenceReportsAsync(session.Id, day, paging));
            reports!.TotalCount.Should().Be(2);
            reports.Items.Should().ContainSingle().Which.EnrollmentId.Should().Be(ids[number - 1]);
        }
    }
}
