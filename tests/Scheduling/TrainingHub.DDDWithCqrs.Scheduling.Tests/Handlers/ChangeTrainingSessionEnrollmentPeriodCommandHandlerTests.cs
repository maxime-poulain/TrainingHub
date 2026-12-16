using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeEnrollmentPeriod;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// <see cref="ChangeTrainingSessionEnrollmentPeriodCommandHandler"/>, judged on what a second
/// session reads back.
/// </summary>
public sealed class ChangeTrainingSessionEnrollmentPeriodCommandHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>Both ends are entered in Brussels time and stored as two instants.</summary>
    [Fact]
    public async Task ReadsBothEndsInBrusselsTime()
    {
        var sessionId = await ADraftAsync();

        (await _fixture.SendAsync(Period(sessionId, new DateOnly(2027, 2, 1), new DateOnly(2027, 6, 10)))).ShouldBeSuccess();

        var stored = (await _fixture.ReadSessionAsync(sessionId))!.EnrollmentPeriod!;
        stored.OpensAt.Should().Be(new DateTimeOffset(2027, 2, 1, 8, 0, 0, TimeSpan.Zero),
            "nine in the morning in Brussels is eight UTC in winter");
        stored.ClosesAt.Should().Be(new DateTimeOffset(2027, 6, 10, 16, 0, 0, TimeSpan.Zero),
            "six in the evening in Brussels is four UTC in summer");
    }

    /// <summary>An enrollment that closes before it opens is refused, and nothing is written.</summary>
    [Fact]
    public async Task ClosingBeforeItOpens_IsRefusedAndWritesNothing()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(Period(sessionId, new DateOnly(2027, 3, 10), new DateOnly(2027, 2, 1)));

        result.ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesBeforeItOpens);
        (await _fixture.ReadSessionAsync(sessionId))!.EnrollmentPeriod.Should().BeNull();
    }

    /// <summary>
    /// A published session's enrollment cannot be made to close before now: the handler judges it
    /// at the instant it read, and nothing is written.
    /// </summary>
    [Fact]
    public async Task OfAPublishedSession_ClosingBeforeNow_IsRefusedAndWritesNothing()
    {
        var sessionId = await _fixture.AReadyDraftAsync();
        (await _fixture.SendAsync(new PublishTrainingSessionCommand { TrainingSessionId = sessionId })).ShouldBeSuccess();
        var before = (await _fixture.ReadSessionAsync(sessionId))!.EnrollmentPeriod;

        var result = await _fixture.SendAsync(Period(sessionId, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 20)));

        result.ShouldContainError(TrainingSessionErrorCodes.EnrollmentAlreadyClosed);
        (await _fixture.ReadSessionAsync(sessionId))!.EnrollmentPeriod.Should().Be(before);
    }

    /// <summary>A version the caller did not read is a conflict, and nothing is written.</summary>
    [Fact]
    public async Task OnAVersionThatIsNotTheStoredOne_IsAConcurrencyConflict()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(Period(
            sessionId, new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 10), expectedVersion: [1, 2, 3, 4, 5, 6, 7, 8]));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadSessionAsync(sessionId))!.EnrollmentPeriod.Should().BeNull();
    }

    /// <summary>A session that is somebody else's is not found.</summary>
    [Fact]
    public async Task OfSomebodyElsesSession_IsNotFound()
    {
        var sessionId = await ADraftAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.SendAsync(Period(sessionId, new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 10)));

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    private async Task<Guid> ADraftAsync()
    {
        var command = new CreateTrainingSessionCommand { TrainingId = _fixture.ATrainingOwnedBy(_fixture.Caller) };
        Result creationResult = await _fixture.SendAsync(command);
        creationResult.ShouldBeSuccess();

        return command.TrainingSessionId;
    }

    // The database these tests run against generates no row version, so a draft's is empty.
    private static ChangeTrainingSessionEnrollmentPeriodCommand Period(
        Guid sessionId, DateOnly opensOn, DateOnly closesOn, byte[]? expectedVersion = null)
        => new()
        {
            TrainingSessionId = sessionId,
            OpensOn = opensOn,
            OpensAt = new TimeOnly(9, 0),
            ClosesOn = closesOn,
            ClosesAt = new TimeOnly(18, 0),
            ExpectedVersion = expectedVersion ?? []
        };
}
