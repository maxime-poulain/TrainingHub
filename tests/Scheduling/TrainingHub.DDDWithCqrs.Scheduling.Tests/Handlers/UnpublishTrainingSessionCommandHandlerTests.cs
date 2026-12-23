using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Withdraw;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Unpublish;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// <see cref="UnpublishTrainingSessionCommandHandler"/>, judged on what a second session reads back.
/// </summary>
public sealed class UnpublishTrainingSessionCommandHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// A published session nobody enrolled in goes back to a draft, and its trainer's calendar
    /// still holds its hours.
    /// </summary>
    [Fact]
    public async Task APublishedSession_GoesBackToADraftThatKeepsItsSlot()
    {
        var sessionId = await APublishedSessionAsync();

        (await _fixture.SendAsync(Unpublish(sessionId))).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(sessionId))!.Status.Should().Be(TrainingSessionStatus.Draft);
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Should().ContainSingle();
    }

    /// <summary>SES-35. Once a colleague declined, the return to draft is stored with the class given back.</summary>
    [Fact]
    public async Task AfterADeclinedReplacement_TheSearchIsForgotten()
    {
        var sessionId = await APublishedSessionAsync();
        var occurrence = (await _fixture.ReadSessionAsync(sessionId))!.Occurrences.Single();
        await _fixture.DeclineCoverAsync(sessionId, occurrence.Id.Value);

        (await _fixture.SendAsync(Unpublish(sessionId))).ShouldBeSuccess();

        var stored = (await _fixture.ReadSessionAsync(sessionId))!;
        stored.Status.Should().Be(TrainingSessionStatus.Draft);
        stored.Occurrences.Single().NeedsReplacement.Should().BeFalse();
        (await _fixture.ReadCalendarAsync(_fixture.Caller))!.Commitments.Single().Schedule.Should().Be(occurrence.Schedule);
    }

    /// <summary>Even with the last seat released, the handler refuses the change before saving.</summary>
    [Fact]
    public async Task AfterTheLastWithdrawal_UnpublishDoesNotSave()
    {
        var sessionId = await _fixture.APublishedSessionAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = sessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        (await _fixture.SendAsync(new WithdrawEnrollmentCommand(enroll.EnrollmentId))).ShouldBeSuccess();

        var result = await _fixture.SendAsync(Unpublish(sessionId), saveFails: new InvalidOperationException());

        result.ShouldContainError(TrainingSessionErrorCodes.EnrollmentHasBegun);
        (await _fixture.ReadSessionAsync(sessionId))!.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>A draft is refused by name.</summary>
    [Fact]
    public async Task ADraft_IsRefused()
    {
        var sessionId = await _fixture.AReadyDraftAsync();

        var result = await _fixture.SendAsync(Unpublish(sessionId));

        result.ShouldContainError(TrainingSessionErrorCodes.NotPublished);
    }

    /// <summary>A session that is somebody else's is not found, and stays published.</summary>
    [Fact]
    public async Task SomebodyElsesSession_IsNotFound()
    {
        var sessionId = await APublishedSessionAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.SendAsync(Unpublish(sessionId));

        result.ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadSessionAsync(sessionId))!.Status.Should().Be(TrainingSessionStatus.Published);
    }

    private async Task<Guid> APublishedSessionAsync()
    {
        var sessionId = await _fixture.AReadyDraftAsync();
        (await _fixture.SendAsync(new PublishTrainingSessionCommand { TrainingSessionId = sessionId })).ShouldBeSuccess();

        return sessionId;
    }

    private static UnpublishTrainingSessionCommand Unpublish(Guid sessionId) => new() { TrainingSessionId = sessionId };
}
