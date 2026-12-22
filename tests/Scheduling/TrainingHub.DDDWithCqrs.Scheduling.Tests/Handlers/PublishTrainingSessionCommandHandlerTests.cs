using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// <see cref="PublishTrainingSessionCommandHandler"/>, judged on what a second session reads back.
/// </summary>
public sealed class PublishTrainingSessionCommandHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>Drafts may name the same room. The first publication reserves it.</summary>
    [Fact]
    public async Task OnlyAPublishedSessionReservesTheRoom()
    {
        var first = await _fixture.AReadyDraftAsync(" bru-a ");
        (await _fixture.SendAsync(Publish(first))).ShouldBeSuccess();
        _fixture.SignInAsAnotherTrainer();
        var competing = await _fixture.AReadyDraftAsync("BRU-A");

        var result = await _fixture.SendAsync(Publish(competing));

        result.ShouldContainError(TrainingSessionErrorCodes.RoomUnavailable);
        (await _fixture.ReadSessionAsync(competing))!.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>A trainer who has already taken a seat elsewhere cannot confirm simultaneous teaching.</summary>
    [Fact]
    public async Task PublishingDuringAnEnrollment_LeavesTheSessionInDraft()
    {
        var attended = await _fixture.APublishedSessionAsync();
        var enrollment = new EnrollInTrainingSessionCommand { TrainingSessionId = attended, Seat = "Onsite" };
        (await _fixture.SendAsync(enrollment)).ShouldBeSuccess();
        _fixture.SignInAsTheParticipatingTrainer();
        var sessionId = await _fixture.AReadyDraftAsync();

        var result = await _fixture.SendAsync(Publish(sessionId));

        result.ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        (await _fixture.ReadSessionAsync(sessionId))!.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>A ready draft of a training on offer is published.</summary>
    [Fact]
    public async Task AReadyDraft_IsPublished()
    {
        var sessionId = await _fixture.AReadyDraftAsync();

        (await _fixture.SendAsync(Publish(sessionId))).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(sessionId))!.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>A draft whose training is not on offer is refused, and stays a draft.</summary>
    [Fact]
    public async Task WhenTheTrainingIsNotOnOffer_IsRefusedAndWritesNothing()
    {
        var sessionId = await _fixture.AReadyDraftAsync();
        _fixture.TrainingsAreOnOffer = false;

        var result = await _fixture.SendAsync(Publish(sessionId));

        result.ShouldContainError(TrainingSessionErrorCodes.TrainingNotOnOffer);
        (await _fixture.ReadSessionAsync(sessionId))!.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>A session that is somebody else's is not found.</summary>
    [Fact]
    public async Task SomebodyElsesSession_IsNotFound()
    {
        var sessionId = await _fixture.AReadyDraftAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.SendAsync(Publish(sessionId));

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>A publication whose save lost a race is a conflict, not an exception.</summary>
    [Fact]
    public async Task WhenTheSaveLosesARace_IsAConcurrencyConflict()
    {
        var sessionId = await _fixture.AReadyDraftAsync();

        var result = await _fixture.SendAsync(
            Publish(sessionId),
            saveFails: new ConcurrencyConflictException("Lost.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    private static PublishTrainingSessionCommand Publish(Guid sessionId) => new() { TrainingSessionId = sessionId };
}
