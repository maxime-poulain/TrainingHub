using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Absences;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Absences;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ChangeSeat;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Withdraw;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// A participant changing the seat they hold for one day through its command handler, and what
/// the query handlers then read, against a database (ADR 0142).
/// </summary>
public sealed class EnrollmentSeatHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// A change moves the seat of its day alone, and the participant's reads say each day's seat,
    /// the change, until when a seat changes, and both ways in.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ForOneDay_MovesThatDaysSeat_AndTheParticipantReadsIt()
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enrollmentId = await EnrolledAsync(trainingSessionId, "Onsite");
        var days = await DaysAsync(trainingSessionId);

        (await ChangeSeatAsync(enrollmentId, days[0], "Remote")).ShouldBeSuccess();

        var listed = (await _fixture.GetMemberEnrollmentsAsync()).Items.Single();
        var read = await _fixture.GetEnrollmentAsync(enrollmentId);
        foreach (var enrollment in new[] { listed, read! })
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
    /// date, on both queries (ENR-52, ENR-34, #310).
    /// </summary>
    /// <param name="postponeTheRemoteDay">Whether the postponed day is the one followed remotely, or the one in the room.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APostponedDay_GivesNoWayIn_ThroughTheSeatHeldForIt(bool postponeTheRemoteDay)
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enrollmentId = await EnrolledAsync(trainingSessionId, "Onsite");
        var days = await DaysAsync(trainingSessionId);
        (await ChangeSeatAsync(enrollmentId, days[1], "Remote")).ShouldBeSuccess();

        await _fixture.PostponeWithoutDateAsync(trainingSessionId, postponeTheRemoteDay ? days[1] : days[0]);

        var listed = (await _fixture.GetMemberEnrollmentsAsync()).Items.Single();
        var read = await _fixture.GetEnrollmentAsync(enrollmentId);
        foreach (var enrollment in new[] { listed, read! })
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
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var trainingId = (await _fixture.ReadSessionAsync(trainingSessionId))!.TrainingId.Value;
        var enrollmentId = await EnrolledAsync(trainingSessionId, "Onsite");
        var days = await DaysAsync(trainingSessionId);

        (await ChangeSeatAsync(enrollmentId, days[1], "Remote")).ShouldBeSuccess();

        var session = (await _fixture.GetTrainingSessionsAsync(trainingId)).Items.Single();
        session.Occurrences.Select(day => (day.OnsiteSeatsTaken, day.RemoteSeatsTaken)).Should().Equal((1, 0), (0, 1));
        var participant = (await _fixture.GetParticipantsAsync(trainingSessionId))!.Items.Should().ContainSingle().Which;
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
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var trainingId = (await _fixture.ReadSessionAsync(trainingSessionId))!.TrainingId.Value;
        var enrollmentId = await EnrolledAsync(trainingSessionId, "Onsite");
        var days = await DaysAsync(trainingSessionId);

        (await ChangeSeatAsync(enrollmentId, days[0], "Remote")).ShouldBeSuccess();
        var afterOneDay = (await _fixture.GetOfferedSessionsAsync(trainingId)).Items.Single().OnsiteSeatsLeft;
        (await ChangeSeatAsync(enrollmentId, days[1], "Remote")).ShouldBeSuccess();
        var afterBothDays = (await _fixture.GetOfferedSessionsAsync(trainingId)).Items.Single().OnsiteSeatsLeft;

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
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync(onsiteCapacity: 1);
        var days = await DaysAsync(trainingSessionId);
        var inTheRoom = await EnrolledAsync(trainingSessionId, "Onsite");
        (await ChangeSeatAsync(inTheRoom, days[1], "Remote")).ShouldBeSuccess();
        _fixture.SignInAsAnotherMember();
        var remote = await EnrolledAsync(trainingSessionId, "Remote");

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
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enrollmentId = await EnrolledAsync(trainingSessionId, "Remote");
        var days = await DaysAsync(trainingSessionId);
        (await ChangeSeatAsync(enrollmentId, days[0], "Onsite")).ShouldBeSuccess();
        var session = await _fixture.ReadSessionAsync(trainingSessionId);
        _fixture.Now = session!.Occurrences.Min(day => day.Schedule.StartsAt);

        var result = await _fixture.SendAsync(
            new ChangeEnrollmentSeatCommand { EnrollmentId = enrollmentId, TrainingOccurrenceId = days[0], Seat = "Onsite" },
            saveFails: new InvalidOperationException("The same seat should not require a commit."));

        result.ShouldBeSuccess();
        (await _fixture.ReadEnrollmentAsync(enrollmentId))!.SeatChanges.Should().ContainSingle();
    }

    /// <summary>
    /// Less than forty-eight hours before a day, its seat no longer changes; a later day's still does.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_LessThanFortyEightHoursBeforeTheDay_IsRefused_AndTakenForALaterDay()
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enrollmentId = await EnrolledAsync(trainingSessionId, "Onsite");
        var session = await _fixture.ReadSessionAsync(trainingSessionId);
        var days = await DaysAsync(trainingSessionId);
        _fixture.Now = session!.Occurrences.Min(day => day.Schedule.StartsAt).AddHours(-47);

        var refusalResult = await ChangeSeatAsync(enrollmentId, days[0], "Remote");
        var result = await ChangeSeatAsync(enrollmentId, days[1], "Remote");

        refusalResult.ShouldContainError(TrainingSessionErrorCodes.SeatChangeTooLate);
        result.ShouldBeSuccess();
    }

    /// <summary>A seat the domain does not know, and a day the session does not have, are refused.</summary>
    [Fact]
    public async Task ChangeSeat_ToAnUnknownSeatOrForAnUnknownDay_IsRefused()
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enrollmentId = await EnrolledAsync(trainingSessionId, "Onsite");
        var days = await DaysAsync(trainingSessionId);

        (await ChangeSeatAsync(enrollmentId, days[0], "Balcony")).ShouldContainError(TrainingSessionErrorCodes.UnknownSeat);
        (await ChangeSeatAsync(enrollmentId, Guid.NewGuid(), "Remote")).ShouldContainError(TrainingSessionErrorCodes.UnknownOccurrence);
    }

    /// <summary>
    /// An enrollment withdrawn has no seat to change, and somebody else's answers what one that
    /// does not exist does.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_OfAWithdrawnEnrollmentOrSomebodyElses_IsRefused()
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var days = await DaysAsync(trainingSessionId);
        var withdrawn = await EnrolledAsync(trainingSessionId, "Onsite");
        (await _fixture.SendAsync(new WithdrawEnrollmentCommand(withdrawn))).ShouldBeSuccess();

        var ofAWithdrawnResult = await ChangeSeatAsync(withdrawn, days[0], "Remote");
        _fixture.SignInAsAnotherMember();
        var ofSomebodyElsesResult = await ChangeSeatAsync(withdrawn, days[0], "Remote");

        ofAWithdrawnResult.ShouldContainError(EnrollmentErrorCodes.NotActive);
        ofSomebodyElsesResult.ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// A completed session takes no change of seat and no withdrawal, and says why itself: it is
    /// completed, not canceled (ADR 0145).
    /// </summary>
    [Fact]
    public async Task ChangeSeatOrWithdraw_InACompletedSession_IsRefusedAsCompleted()
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var days = await DaysAsync(trainingSessionId);
        var enrollmentId = await EnrolledAsync(trainingSessionId, "Onsite");
        await _fixture.CompleteAsync(trainingSessionId);

        var changeSeatResult = await ChangeSeatAsync(enrollmentId, days[0], "Remote");
        var withdrawalResult = await _fixture.SendAsync(new WithdrawEnrollmentCommand(enrollmentId));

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
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var days = await DaysAsync(trainingSessionId);
        var enrollmentId = await EnrolledAsync(trainingSessionId, "Onsite");
        (await _fixture.SendAsync(new CancelTrainingSessionCommand
        {
            TrainingSessionId = trainingSessionId,
            Cause = "VenueUnavailable"
        })).ShouldBeSuccess();

        var changeSeatResult = await ChangeSeatAsync(enrollmentId, days[0], "Remote");
        var withdrawalResult = await _fixture.SendAsync(new WithdrawEnrollmentCommand(enrollmentId));

        changeSeatResult.ShouldContainError(TrainingSessionErrorCodes.Canceled);
        withdrawalResult.ShouldContainError(TrainingSessionErrorCodes.Canceled);
    }

    /// <summary>
    /// A race lost to another request on the session answers a conflict to read again, never an error.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_LosingTheRaceForTheRoom_AnswersAConflict()
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enrollmentId = await EnrolledAsync(trainingSessionId, "Remote");
        var days = await DaysAsync(trainingSessionId);

        var result = await _fixture.SendAsync(
            new ChangeEnrollmentSeatCommand { EnrollmentId = enrollmentId, TrainingOccurrenceId = days[0], Seat = "Onsite" },
            saveFails: new ConcurrencyConflictException("The session changed.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    private async Task<Guid> EnrolledAsync(Guid trainingSessionId, string seat)
    {
        var command = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = seat };
        (await _fixture.SendAsync(command)).ShouldBeSuccess();

        return command.EnrollmentId;
    }

    private Task<Result> ChangeSeatAsync(Guid enrollmentId, Guid trainingOccurrenceId, string seat)
        => _fixture.SendAsync(new ChangeEnrollmentSeatCommand
        {
            EnrollmentId = enrollmentId,
            TrainingOccurrenceId = trainingOccurrenceId,
            Seat = seat
        });

    // The session's days in the order they are held.
    private async Task<Guid[]> DaysAsync(Guid trainingSessionId)
        => [.. (await _fixture.ReadSessionAsync(trainingSessionId))!.Occurrences
            .OrderBy(day => day.Schedule.StartsAt)
            .Select(day => day.Id.Value)];

    /// <summary>Review is private to administration and retraction preserves the seat.</summary>
    [Fact]
    public async Task AbsenceReportRoundTripsWithoutChangingTheSeat()
    {
        var session = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enrollment = await EnrolledAsync(session, "Remote");
        var day = (await DaysAsync(session))[0];
        var command = new ReportAbsenceCommand { EnrollmentId = enrollment, TrainingOccurrenceId = day, RequestJustification = true };
        (await _fixture.SendAsync(command, saveFails: new ConcurrencyConflictException("Session changed.", new InvalidOperationException())))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.SendAsync(command)).ShouldBeSuccess();
        (await _fixture.GetAbsenceReportsAsync(session, day))!.Items.Single().AbsenceStatus.Should().Be("Reported");
        (await _fixture.GetPendingAbsencesAsync()).Items.Should().BeEmpty();
        var review = new ReviewAbsenceCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            ReportedAt = Moments.Now,
            Accepted = true
        };
        (await _fixture.SendAsync(review)).ShouldContainError(ErrorCodes.NotFound);
        _fixture.ActingForCenter = true;
        (await _fixture.GetPendingAbsencesAsync()).Items.Single().AbsenceStatus.Should().Be("Pending");
        (await _fixture.SendAsync(review)).ShouldBeSuccess();
        (await _fixture.GetPendingAbsencesAsync()).Items.Should().BeEmpty();
        _fixture.ActingForCenter = false;
        var read = (await _fixture.GetEnrollmentAsync(enrollment))!;
        read.Session!.Occurrences.Single(item => item.Id == day).AbsenceStatus.Should().Be("Accepted");
        read.Seat.Should().Be("Remote");
        (await _fixture.SendAsync(new RetractAbsenceCommand { EnrollmentId = enrollment, TrainingOccurrenceId = day }))
            .ShouldBeSuccess();
        (await _fixture.GetEnrollmentAsync(enrollment))!.Session!.Occurrences.Should().OnlyContain(item => item.AbsenceStatus == null);
    }
}
