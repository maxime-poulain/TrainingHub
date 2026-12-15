using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Discard;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// <see cref="CancelTrainingSessionCommandHandler"/> and <see cref="DiscardTrainingSessionCommandHandler"/>,
/// judged on what a second session reads back: the two ways a trainer gives a session's hours back.
/// </summary>
public sealed class CancelAndDiscardTrainingSessionCommandHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// Canceling a published session keeps the trainer's cause, the instant and the account, frees
    /// the calendar, and a second cancellation finds it already canceled.
    /// </summary>
    [Fact]
    public async Task Cancel_KeepsTheCause_FreesTheCalendar_AndIsRefusedTwice()
    {
        var sessionId = await APublishedSessionAsync();

        (await _fixture.SendAsync(Cancel(sessionId, "TrainerUnavailable"))).ShouldBeSuccess();

        var stored = (await _fixture.ReadSessionAsync(sessionId))!;
        stored.Status.Should().Be(TrainingSessionStatus.Canceled);
        stored.Cancellation!.Cause.Should().Be(CancellationCause.TrainerUnavailable);
        stored.Cancellation.CanceledBy.Should().Be(_fixture.CallerAccount);
        stored.Cancellation.Note.Should().BeNull();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().BeEmpty();

        (await _fixture.SendAsync(Cancel(sessionId, "Other")))
            .ShouldContainError(TrainingSessionErrorCodes.Canceled);
    }

    /// <summary>
    /// A cause only the system records is refused before the session is touched.
    /// </summary>
    [Fact]
    public async Task Cancel_ForACauseOnlyTheSystemRecords_IsRefused()
    {
        var sessionId = await APublishedSessionAsync();

        (await _fixture.SendAsync(Cancel(sessionId, "TrainerWithdrawn")))
            .ShouldContainError(TrainingSessionErrorCodes.UnknownCancellationCause);

        (await _fixture.ReadSessionAsync(sessionId))!.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// Discarding a draft deletes it and frees the calendar.
    /// </summary>
    [Fact]
    public async Task Discard_DeletesTheDraft_AndFreesTheCalendar()
    {
        var sessionId = await _fixture.AReadyDraftAsync();

        (await _fixture.SendAsync(new DiscardTrainingSessionCommand { TrainingSessionId = sessionId })).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(sessionId)).Should().BeNull();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// A draft that is somebody else's is not found, and stays.
    /// </summary>
    [Fact]
    public async Task Discard_SomebodyElsesDraft_IsNotFound()
    {
        var sessionId = await _fixture.AReadyDraftAsync();
        _fixture.SignInAsAnotherTrainer();

        (await _fixture.SendAsync(new DiscardTrainingSessionCommand { TrainingSessionId = sessionId }))
            .ShouldContainError(ErrorCodes.NotFound);

        (await _fixture.ReadSessionAsync(sessionId)).Should().NotBeNull();
    }

    private async Task<Guid> APublishedSessionAsync()
    {
        var sessionId = await _fixture.AReadyDraftAsync();
        (await _fixture.SendAsync(new PublishTrainingSessionCommand { TrainingSessionId = sessionId })).ShouldBeSuccess();

        return sessionId;
    }

    private static CancelTrainingSessionCommand Cancel(Guid sessionId, string cause)
        => new() { TrainingSessionId = sessionId, Cause = cause };
}
