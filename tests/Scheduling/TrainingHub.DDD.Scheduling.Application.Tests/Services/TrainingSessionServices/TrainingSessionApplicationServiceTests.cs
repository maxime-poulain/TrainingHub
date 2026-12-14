using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Services.TrainingSessionServices;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.TrainingSessionServices;

/// <summary>
/// The use cases of <see cref="TrainingSessionApplicationService"/>, each run as a request would
/// run it and judged on what a second session reads back.
/// </summary>
public sealed class TrainingSessionApplicationServiceTests : IAsyncLifetime
{
    // Brussels is one hour ahead of UTC on that day, and it is well after Moments.Now.
    private static readonly DateOnly Day = new(2027, 3, 15);

    private TrainingSessionServiceTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionServiceTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>A session starts as a draft whose trainer is the account that owns the training.</summary>
    [Fact]
    public async Task Create_ForOnesOwnTraining_StoresADraftOfThatTrainer()
    {
        var trainingId = _fixture.ATrainingOwnedBy(_fixture.Caller);

        var created = (await CreateAsync(trainingId)).ShouldBeSuccess();

        created.TrainingId.Should().Be(trainingId);
        created.Status.Should().Be(TrainingSessionStatus.Draft.Name);
        created.Occurrences.Should().BeEmpty();

        var stored = await _fixture.ReadSessionAsync(created.Id);
        stored!.TrainerId.Should().Be(_fixture.Caller);
        stored.TrainingId.Value.Should().Be(trainingId);
        stored.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>A training the Catalog does not know starts no session.</summary>
    [Fact]
    public async Task Create_ForAnUnknownTraining_IsNotFound()
    {
        var result = await CreateAsync(Guid.NewGuid());

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>A training that is somebody else's answers exactly what an unknown one does.</summary>
    [Fact]
    public async Task Create_ForSomebodyElsesTraining_IsNotFound()
    {
        var trainingId = _fixture.ATrainingOwnedBy(UserId.Generate());

        var result = await CreateAsync(trainingId);

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// Planning writes both aggregates: the occurrence in the session, the commitment in the
    /// calendar of its trainer, opened on the way because it was the trainer's first.
    /// </summary>
    [Fact]
    public async Task PlanOccurrence_AddsTheOccurrence_AndCommitsTheTrainer()
    {
        var session = await ADraftAsync();

        var planned = (await PlanAsync(session.Id, new TimeOnly(9, 0), new TimeOnly(12, 0))).ShouldBeSuccess();

        planned.StartsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero),
            "nine in the morning in Brussels is eight UTC in winter");
        planned.EndsAt.Should().Be(new DateTimeOffset(2027, 3, 15, 11, 0, 0, TimeSpan.Zero));

        var stored = await _fixture.ReadSessionAsync(session.Id);
        stored!.Occurrences.Should().ContainSingle().Which.Id.Value.Should().Be(planned.Id);

        var calendar = await _fixture.ReadCalendarAsync(_fixture.Caller);
        var commitment = calendar!.Commitments.Should().ContainSingle().Subject;
        commitment.TrainingSessionId.Value.Should().Be(session.Id);
        commitment.TrainingOccurrenceId.Value.Should().Be(planned.Id);
        commitment.Schedule.Should().Be(stored.Occurrences.Single().Schedule);
    }

    /// <summary>A second occurrence joins the calendar the first one opened.</summary>
    [Fact]
    public async Task PlanOccurrence_ASecondTime_ExtendsTheSameCalendar()
    {
        var session = await ADraftAsync();
        (await PlanAsync(session.Id, new TimeOnly(9, 0), new TimeOnly(12, 0))).ShouldBeSuccess();

        (await PlanAsync(session.Id, new TimeOnly(13, 0), new TimeOnly(16, 0))).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(session.Id))!.Occurrences.Should().HaveCount(2);
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().HaveCount(2);
    }

    /// <summary>
    /// The rule one session cannot see: the trainer is taken by another of their sessions, so
    /// the calendar refuses and neither aggregate is written.
    /// </summary>
    [Fact]
    public async Task PlanOccurrence_WhileTheTrainerIsTakenByAnotherSession_IsRefusedAndWritesNothing()
    {
        var first = await ADraftAsync();
        var second = await ADraftAsync();
        (await PlanAsync(first.Id, new TimeOnly(9, 0), new TimeOnly(12, 0))).ShouldBeSuccess();

        var result = await PlanAsync(second.Id, new TimeOnly(11, 0), new TimeOnly(14, 0));

        result.ShouldContainError(TrainerCalendarErrorCodes.Overlap);
        (await _fixture.ReadSessionAsync(second.Id))!.Occurrences.Should().BeEmpty();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().ContainSingle();
    }

    /// <summary>The session's own rule still speaks first: two of its occurrences cannot overlap.</summary>
    [Fact]
    public async Task PlanOccurrence_OverlappingAnotherOfTheSameSession_IsRefusedByTheSession()
    {
        var session = await ADraftAsync();
        (await PlanAsync(session.Id, new TimeOnly(9, 0), new TimeOnly(12, 0))).ShouldBeSuccess();

        var result = await PlanAsync(session.Id, new TimeOnly(11, 0), new TimeOnly(14, 0));

        result.ShouldContainError(TrainingSessionErrorCodes.OccurrencesOverlap);
    }

    /// <summary>The clock handed to the domain is the one the use case read: the past is refused.</summary>
    [Fact]
    public async Task PlanOccurrence_InThePast_IsRefused()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(service => service.PlanOccurrenceAsync(
            session.Id,
            new TrainingOccurrencePlanningRequest
            {
                Day = DateOnly.FromDateTime(Moments.Now.UtcDateTime).AddDays(-1),
                StartsAt = new TimeOnly(9, 0),
                EndsAt = new TimeOnly(12, 0)
            }));

        result.ShouldContainError(TrainingSessionErrorCodes.OccurrenceInThePast);
    }

    /// <summary>A time the clocks skip in Brussels is the domain's refusal, passed through.</summary>
    [Fact]
    public async Task PlanOccurrence_AtATimeThatDoesNotExistInBrussels_IsRefused()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(service => service.PlanOccurrenceAsync(
            session.Id,
            new TrainingOccurrencePlanningRequest
            {
                Day = new DateOnly(2027, 3, 28),
                StartsAt = new TimeOnly(2, 30),
                EndsAt = new TimeOnly(5, 0)
            }));

        result.ShouldContainError(TrainingSessionErrorCodes.LocalTimeDoesNotExist);
    }

    /// <summary>A session that is somebody else's is not found, and stays untouched.</summary>
    [Fact]
    public async Task PlanOccurrence_InSomebodyElsesSession_IsNotFound()
    {
        var session = await ADraftAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await PlanAsync(session.Id, new TimeOnly(9, 0), new TimeOnly(12, 0));

        result.ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadSessionAsync(session.Id))!.Occurrences.Should().BeEmpty();
    }

    /// <summary>A save that lost a race on either version is a conflict, not an exception.</summary>
    [Fact]
    public async Task PlanOccurrence_WhenTheSaveLosesARace_IsAConcurrencyConflict()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(
            service => service.PlanOccurrenceAsync(session.Id, Request(new TimeOnly(9, 0), new TimeOnly(12, 0))),
            saveFails: new ConcurrencyConflictException("Lost.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>Two requests opening the same trainer's first calendar: the loser is a conflict too.</summary>
    [Fact]
    public async Task PlanOccurrence_WhenTheCalendarWasOpenedMeanwhile_IsAConcurrencyConflict()
    {
        var session = await ADraftAsync();

        var result = await _fixture.RunAsync(
            service => service.PlanOccurrenceAsync(session.Id, Request(new TimeOnly(9, 0), new TimeOnly(12, 0))),
            saveFails: new UniqueConstraintViolationException("Taken.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>A session is read with its occurrences in the order they take place.</summary>
    [Fact]
    public async Task GetById_AnswersTheSessionWithItsOccurrencesInOrder()
    {
        var session = await ADraftAsync();
        var afternoon = (await PlanAsync(session.Id, new TimeOnly(13, 0), new TimeOnly(16, 0))).ShouldBeSuccess();
        var morning = (await PlanAsync(session.Id, new TimeOnly(9, 0), new TimeOnly(12, 0))).ShouldBeSuccess();

        var read = (await _fixture.RunAsync(service => service.GetByIdAsync(session.Id))).ShouldBeSuccess();

        read.Id.Should().Be(session.Id);
        read.Occurrences.Select(occurrence => occurrence.Id).Should().Equal(morning.Id, afternoon.Id);
    }

    /// <summary>A session that is somebody else's is not found rather than refused.</summary>
    [Fact]
    public async Task GetById_OfSomebodyElsesSession_IsNotFound()
    {
        var session = await ADraftAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.RunAsync(service => service.GetByIdAsync(session.Id));

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    private async Task<TrainingSessionDto> ADraftAsync()
        => (await CreateAsync(_fixture.ATrainingOwnedBy(_fixture.Caller))).ShouldBeSuccess();

    private Task<Shared.Common.Results.Result<TrainingSessionDto>> CreateAsync(Guid trainingId)
        => _fixture.RunAsync(service => service.CreateAsync(new TrainingSessionCreationRequest { TrainingId = trainingId }));

    private Task<Shared.Common.Results.Result<TrainingOccurrenceDto>> PlanAsync(Guid sessionId, TimeOnly startsAt, TimeOnly endsAt)
        => _fixture.RunAsync(service => service.PlanOccurrenceAsync(sessionId, Request(startsAt, endsAt)));

    private static TrainingOccurrencePlanningRequest Request(TimeOnly startsAt, TimeOnly endsAt)
        => new() { Day = Day, StartsAt = startsAt, EndsAt = endsAt };
}
