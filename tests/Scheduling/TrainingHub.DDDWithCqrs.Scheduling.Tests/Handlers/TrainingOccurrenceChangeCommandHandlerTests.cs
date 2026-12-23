using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.AddOccurrences;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeOccurrenceSchedule;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.PlanOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RemoveOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RescheduleOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// The three handlers that change an occurrence once it is planned — move it, remove it,
/// reschedule it — judged on what a second session reads back.
/// </summary>
/// <remarks>
/// The ready draft holds one occurrence on 15 March 2027, from nine to noon in Brussels, which is
/// eight to eleven UTC.
/// </remarks>
public sealed class TrainingOccurrenceChangeCommandHandlerTests : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2027, 3, 15);

    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// A draft's occurrence moves in the session and the calendar, and leaves no trace; a version
    /// the caller did not read is a conflict.
    /// </summary>
    [Fact]
    public async Task ChangeOccurrenceSchedule_MovesItOnTheVersionRead()
    {
        var sessionId = await _fixture.AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(sessionId);

        (await _fixture.SendAsync(Move(sessionId, occurrenceId, expectedVersion: [9, 9, 9, 9, 9, 9, 9, 9])))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.SendAsync(Move(sessionId, occurrenceId, expectedVersion: []))).ShouldBeSuccess();

        var occurrence = (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Single();
        occurrence.Schedule.StartsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 12, 0, 0, TimeSpan.Zero));
        occurrence.Reschedules.Should().BeEmpty();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Single().Schedule
            .Should().Be(occurrence.Schedule);
    }

    /// <summary>SES-35. Once a colleague declined, a new time is stored with the class given back.</summary>
    [Fact]
    public async Task ChangeOccurrenceSchedule_AfterADeclinedReplacement_ForgetsTheSearch()
    {
        var sessionId = await _fixture.AReadyDraftAsync();
        (await _fixture.SendAsync(new PublishTrainingSessionCommand { TrainingSessionId = sessionId })).ShouldBeSuccess();
        var occurrenceId = await OnlyOccurrenceIdAsync(sessionId);
        await _fixture.DeclineCoverAsync(sessionId, occurrenceId);

        (await _fixture.SendAsync(Move(sessionId, occurrenceId, expectedVersion: []))).ShouldBeSuccess();

        var occurrence = (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Single();
        occurrence.Schedule.StartsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 12, 0, 0, TimeSpan.Zero));
        occurrence.NeedsReplacement.Should().BeFalse();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Single().Schedule.Should().Be(occurrence.Schedule);
    }

    /// <summary>A date added to a published session is held to the trainer's own seat, as publication is.</summary>
    [Fact]
    public async Task PlanOccurrence_WhileTheTrainerAttendsAnotherSession_LeavesThePublishedSessionAsItWas()
    {
        var (sessionId, _) = await APublishedClassOfAnAttendingTrainerAsync();

        var result = await _fixture.SendAsync(Plan(sessionId, new TimeOnly(11, 0), new TimeOnly(12, 30)));

        result.ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        await ShouldKeepItsOnlyClassAsync(sessionId);
        (await _fixture.SendAsync(Plan(sessionId, new TimeOnly(8, 0), new TimeOnly(9, 0)))).ShouldBeSuccess();
    }

    /// <summary>Every date taken by the trainer's own seat is reported by its position, and none is added.</summary>
    [Fact]
    public async Task AddOccurrences_WhileTheTrainerAttendsAnotherSession_ReportsEachDateAndAddsNone()
    {
        var (sessionId, _) = await APublishedClassOfAnAttendingTrainerAsync();
        var free = Slot(new TimeOnly(8, 0), new TimeOnly(9, 0));

        var result = await _fixture.SendAsync(new AddTrainingOccurrencesCommand(sessionId, new(
        [
            free,
            Slot(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Slot(new TimeOnly(10, 30), new TimeOnly(11, 30))
        ])));

        var errors = result.ShouldBeFailure();
        errors.Should().OnlyContain(error => error.ErrorCode == TrainingSessionErrorCodes.CommitmentConflict);
        errors.Select(error => error.ItemIndex).Should().Equal(1, 2);
        await ShouldKeepItsOnlyClassAsync(sessionId);
        (await _fixture.SendAsync(new AddTrainingOccurrencesCommand(sessionId, new([free])))).ShouldBeSuccess();
    }

    /// <summary>A class of a published session cannot move onto the hours its trainer attends elsewhere.</summary>
    [Fact]
    public async Task ChangeOccurrenceSchedule_WhileTheTrainerAttendsAnotherSession_LeavesThePublishedClassWhereItWas()
    {
        var (sessionId, occurrenceId) = await APublishedClassOfAnAttendingTrainerAsync();

        var result = await _fixture.SendAsync(
            Move(sessionId, occurrenceId, expectedVersion: [], new TimeOnly(11, 0), new TimeOnly(14, 0)));

        result.ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        await ShouldKeepItsOnlyClassAsync(sessionId);
        (await _fixture.SendAsync(Move(sessionId, occurrenceId, expectedVersion: [], new TimeOnly(12, 0), new TimeOnly(15, 0))))
            .ShouldBeSuccess();
    }

    /// <summary>A draft may still be prepared on hours its trainer attends elsewhere. Publication checks them.</summary>
    [Fact]
    public async Task ADraft_MayUseTheHoursItsTrainerAttendsElsewhere()
    {
        await AttendElsewhereAsync();
        var sessionId = await _fixture.AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(sessionId);

        (await _fixture.SendAsync(Move(sessionId, occurrenceId, expectedVersion: [], new TimeOnly(9, 0), new TimeOnly(10, 0))))
            .ShouldBeSuccess();
        (await _fixture.SendAsync(Plan(sessionId, new TimeOnly(10, 0), new TimeOnly(11, 0)))).ShouldBeSuccess();
        (await _fixture.SendAsync(new AddTrainingOccurrencesCommand(
            sessionId, new([Slot(new TimeOnly(11, 0), new TimeOnly(12, 0))])))).ShouldBeSuccess();
    }

    // The trainer holds a seat from nine to noon in somebody else's session.
    private async Task AttendElsewhereAsync()
    {
        var attended = await _fixture.APublishedSessionAsync();
        (await _fixture.SendAsync(new EnrollInTrainingSessionCommand { TrainingSessionId = attended, Seat = "Onsite" }))
            .ShouldBeSuccess();
        _fixture.SignInAsTheParticipatingTrainer();
    }

    // That trainer teaches their own published session the same day, from one to four.
    private async Task<(Guid SessionId, Guid OccurrenceId)> APublishedClassOfAnAttendingTrainerAsync()
    {
        await AttendElsewhereAsync();
        var sessionId = await _fixture.AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(sessionId);
        (await _fixture.SendAsync(Move(sessionId, occurrenceId, expectedVersion: []))).ShouldBeSuccess();
        (await _fixture.SendAsync(new PublishTrainingSessionCommand { TrainingSessionId = sessionId })).ShouldBeSuccess();

        return (sessionId, occurrenceId);
    }

    private async Task ShouldKeepItsOnlyClassAsync(Guid sessionId)
    {
        var schedule = (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Should().ContainSingle().Which.Schedule;
        schedule.StartsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 12, 0, 0, TimeSpan.Zero));
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().ContainSingle().Which.Schedule.Should().Be(schedule);
    }

    private static PlanTrainingOccurrenceCommand Plan(Guid sessionId, TimeOnly startsAt, TimeOnly endsAt)
        => new() { TrainingSessionId = sessionId, Day = Day, StartsAt = startsAt, EndsAt = endsAt };

    private static TrainingOccurrencePlanningRequest Slot(TimeOnly startsAt, TimeOnly endsAt)
        => new() { Day = Day, StartsAt = startsAt, EndsAt = endsAt };

    /// <summary>
    /// An occurrence the session does not have is refused by name.
    /// </summary>
    [Fact]
    public async Task RemoveOccurrence_ThatTheSessionDoesNotHave_IsRefused()
    {
        var sessionId = await _fixture.AReadyDraftAsync();

        (await _fixture.SendAsync(new RemoveTrainingOccurrenceCommand
        {
            TrainingSessionId = sessionId,
            TrainingOccurrenceId = Guid.NewGuid(),
            ExpectedVersion = []
        })).ShouldContainError(TrainingSessionErrorCodes.UnknownOccurrence);
    }

    /// <summary>
    /// A draft's occurrence is removed, and its hours go back.
    /// </summary>
    [Fact]
    public async Task RemoveOccurrence_OfADraft_FreesItsHours()
    {
        var sessionId = await _fixture.AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(sessionId);

        (await _fixture.SendAsync(new RemoveTrainingOccurrenceCommand
        {
            TrainingSessionId = sessionId,
            TrainingOccurrenceId = occurrenceId,
            ExpectedVersion = []
        })).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Should().BeEmpty();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// An occurrence of a published session that has begun is neither moved nor removed by an
    /// ordinary edit, and the refusal saves nothing.
    /// </summary>
    [Fact]
    public async Task ChangeAndRemoveOccurrence_OnceItHasBegun_AreRefusedWithoutSaving()
    {
        var sessionId = await _fixture.AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(sessionId);
        (await _fixture.SendAsync(new PublishTrainingSessionCommand { TrainingSessionId = sessionId })).ShouldBeSuccess();
        var before = (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Single().Schedule;
        _fixture.Now = before.StartsAt;

        (await _fixture.SendAsync(Move(sessionId, occurrenceId, expectedVersion: [])))
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceBegun);
        (await _fixture.SendAsync(new RemoveTrainingOccurrenceCommand
        {
            TrainingSessionId = sessionId,
            TrainingOccurrenceId = occurrenceId,
            ExpectedVersion = []
        })).ShouldContainError(TrainingSessionErrorCodes.OccurrenceBegun);

        (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Single().Schedule.Should().Be(before);
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Single().Schedule.Should().Be(before);
    }

    /// <summary>
    /// An unforeseen move of a published session's occurrence is kept, with the caller's account.
    /// </summary>
    [Fact]
    public async Task RescheduleOccurrence_KeepsTheTrace()
    {
        var sessionId = await _fixture.AReadyDraftAsync();
        var occurrenceId = await OnlyOccurrenceIdAsync(sessionId);
        (await _fixture.SendAsync(new PublishTrainingSessionCommand { TrainingSessionId = sessionId })).ShouldBeSuccess();

        (await _fixture.SendAsync(Reschedule(sessionId, occurrenceId, "Unforeseen"))).ShouldBeSuccess();

        var reschedule = (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Single().Reschedules.Single();
        reschedule.Reason.Should().Be(RescheduleReason.Unforeseen);
        reschedule.RescheduledBy.Should().Be(_fixture.CallerAccount);
        reschedule.Note.Should().BeNull();
    }

    private async Task<Guid> OnlyOccurrenceIdAsync(Guid sessionId)
        => (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Single().Id.Value;

    private static ChangeTrainingOccurrenceScheduleCommand Move(
        Guid sessionId, Guid occurrenceId, byte[] expectedVersion, TimeOnly? startsAt = null, TimeOnly? endsAt = null)
        => new()
        {
            TrainingSessionId = sessionId,
            TrainingOccurrenceId = occurrenceId,
            Day = Day,
            StartsAt = startsAt ?? new TimeOnly(13, 0),
            EndsAt = endsAt ?? new TimeOnly(16, 0),
            ExpectedVersion = expectedVersion
        };

    private static RescheduleTrainingOccurrenceCommand Reschedule(Guid sessionId, Guid occurrenceId, string reason)
        => new()
        {
            TrainingSessionId = sessionId,
            TrainingOccurrenceId = occurrenceId,
            Day = Day.AddDays(1),
            StartsAt = new TimeOnly(9, 0),
            EndsAt = new TimeOnly(12, 0),
            Reason = reason
        };
}
