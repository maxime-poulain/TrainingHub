using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.PlanOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// <see cref="PlanTrainingOccurrenceCommandHandler"/>, judged on what a second session reads back.
/// </summary>
public sealed class PlanTrainingOccurrenceCommandHandlerTests : IAsyncLifetime
{
    // Brussels is one hour ahead of UTC on that day, and it is well after Moments.Now.
    private static readonly DateOnly Day = new(2027, 3, 15);

    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// Planning writes both aggregates: the occurrence in the session, under the identifier the
    /// command minted, and the commitment in the calendar of its trainer, opened on the way
    /// because it was the trainer's first.
    /// </summary>
    [Fact]
    public async Task AddsTheOccurrence_AndCommitsTheTrainer()
    {
        var sessionId = await ADraftAsync();
        var command = Plan(sessionId, new TimeOnly(9, 0), new TimeOnly(12, 0));

        (await _fixture.SendAsync(command)).ShouldBeSuccess();

        var stored = await _fixture.ReadSessionAsync(sessionId);
        var occurrence = stored!.Occurrences.Should().ContainSingle().Subject;
        occurrence.Id.Value.Should().Be(command.TrainingOccurrenceId);
        occurrence.Schedule.StartsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero),
            "nine in the morning in Brussels is eight UTC in winter");
        occurrence.Schedule.EndsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 11, 0, 0, TimeSpan.Zero));

        var calendar = await _fixture.ReadCalendarAsync(_fixture.Caller);
        var commitment = calendar!.Commitments.Should().ContainSingle().Subject;
        commitment.TrainingSessionId.Value.Should().Be(sessionId);
        commitment.TrainingOccurrenceId.Value.Should().Be(command.TrainingOccurrenceId);
        commitment.Schedule.Should().Be(occurrence.Schedule);
    }

    /// <summary>A second occurrence joins the calendar the first one opened.</summary>
    [Fact]
    public async Task ASecondTime_ExtendsTheSameCalendar()
    {
        var sessionId = await ADraftAsync();
        (await _fixture.SendAsync(Plan(sessionId, new TimeOnly(9, 0), new TimeOnly(12, 0)))).ShouldBeSuccess();

        (await _fixture.SendAsync(Plan(sessionId, new TimeOnly(13, 0), new TimeOnly(16, 0)))).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Should().HaveCount(2);
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().HaveCount(2);
    }

    /// <summary>
    /// The rule one session cannot see: the trainer is taken by another of their sessions, so
    /// the calendar refuses and neither aggregate is written.
    /// </summary>
    [Fact]
    public async Task WhileTheTrainerIsTakenByAnotherSession_IsRefusedAndWritesNothing()
    {
        var first = await ADraftAsync();
        var second = await ADraftAsync();
        (await _fixture.SendAsync(Plan(first, new TimeOnly(9, 0), new TimeOnly(12, 0)))).ShouldBeSuccess();

        var result = await _fixture.SendAsync(Plan(second, new TimeOnly(11, 0), new TimeOnly(14, 0)));

        result.ShouldContainError(TrainerCalendarErrorCodes.Overlap);
        (await _fixture.ReadSessionAsync(second))!.Occurrences.Should().BeEmpty();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().ContainSingle();
    }

    /// <summary>The session's own rule still speaks first: two of its occurrences cannot overlap.</summary>
    [Fact]
    public async Task OverlappingAnotherOfTheSameSession_IsRefusedByTheSession()
    {
        var sessionId = await ADraftAsync();
        (await _fixture.SendAsync(Plan(sessionId, new TimeOnly(9, 0), new TimeOnly(12, 0)))).ShouldBeSuccess();

        var result = await _fixture.SendAsync(Plan(sessionId, new TimeOnly(11, 0), new TimeOnly(14, 0)));

        result.ShouldContainError(TrainingSessionErrorCodes.OccurrencesOverlap);
    }

    /// <summary>The clock handed to the domain is the one the handler read: the past is refused.</summary>
    [Fact]
    public async Task InThePast_IsRefused()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(new PlanTrainingOccurrenceCommand
        {
            TrainingSessionId = sessionId,
            Day = DateOnly.FromDateTime(Moments.Now.UtcDateTime).AddDays(-1),
            StartsAt = new TimeOnly(9, 0),
            EndsAt = new TimeOnly(12, 0)
        });

        result.ShouldContainError(TrainingSessionErrorCodes.OccurrenceInThePast);
    }

    /// <summary>A time the clocks skip in Brussels is the domain's refusal, passed through.</summary>
    [Fact]
    public async Task AtATimeThatDoesNotExistInBrussels_IsRefused()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(new PlanTrainingOccurrenceCommand
        {
            TrainingSessionId = sessionId,
            Day = new DateOnly(2027, 3, 28),
            StartsAt = new TimeOnly(2, 30),
            EndsAt = new TimeOnly(5, 0)
        });

        result.ShouldContainError(TrainingSessionErrorCodes.LocalTimeDoesNotExist);
    }

    /// <summary>A session that is somebody else's is not found, and stays untouched.</summary>
    [Fact]
    public async Task InSomebodyElsesSession_IsNotFound()
    {
        var sessionId = await ADraftAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.SendAsync(Plan(sessionId, new TimeOnly(9, 0), new TimeOnly(12, 0)));

        result.ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Should().BeEmpty();
    }

    /// <summary>A save that lost a race on either version is a conflict, not an exception.</summary>
    [Fact]
    public async Task WhenTheSaveLosesARace_IsAConcurrencyConflict()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(
            Plan(sessionId, new TimeOnly(9, 0), new TimeOnly(12, 0)),
            saveFails: new ConcurrencyConflictException("Lost.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>Two requests opening the same trainer's first calendar: the loser is a conflict too.</summary>
    [Fact]
    public async Task WhenTheCalendarWasOpenedMeanwhile_IsAConcurrencyConflict()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(
            Plan(sessionId, new TimeOnly(9, 0), new TimeOnly(12, 0)),
            saveFails: new UniqueConstraintViolationException("Taken.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    private async Task<Guid> ADraftAsync()
    {
        var command = new CreateTrainingSessionCommand { TrainingId = _fixture.ATrainingOwnedBy(_fixture.Caller) };
        Result creationResult = await _fixture.SendAsync(command);
        creationResult.ShouldBeSuccess();

        return command.TrainingSessionId;
    }

    private static PlanTrainingOccurrenceCommand Plan(Guid sessionId, TimeOnly startsAt, TimeOnly endsAt)
        => new() { TrainingSessionId = sessionId, Day = Day, StartsAt = startsAt, EndsAt = endsAt };
}
