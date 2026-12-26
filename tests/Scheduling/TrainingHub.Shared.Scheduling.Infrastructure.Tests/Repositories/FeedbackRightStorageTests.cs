using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>What counts against a member, written and read back through the mapping (ADR 0225).</summary>
public sealed class FeedbackRightStorageTests : IAsyncLifetime
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>Every warning comes back with its ground and its instant, and so does the suspension.</summary>
    [Fact]
    public async Task TheWarningsAndTheSuspension_ComeBackAsTheyWereDecided()
    {
        var ana = UserId.Generate();
        var second = CompletedAt.AddDays(1).AddMilliseconds(7);
        await PublishedSessions.WarnAsync(_store, ana, CompletedAt, second);

        var right = await ReadAsync(ana);

        FeedbackRight.ActiveWarnings(right, second).Select(warning => (warning.DecidedAt, warning.Ground))
            .Should().Equal((CompletedAt, ReportGround.Insulting), (second, ReportGround.Insulting));
        FeedbackRight.SuspendedUntil(right, second).Should().BeNull();

        await using (var context = _store.OpenSession())
        {
            var repository = new FeedbackRightRepository(context);
            var stored = (await repository.GetByMemberAsync(ana))!;
            stored.Warn(Surveys.Removed(ana, second.AddMilliseconds(1))).ShouldBeSuccess();
            repository.Update(stored);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        right = await ReadAsync(ana);
        FeedbackRight.ActiveWarnings(right, second).Should().HaveCount(3);
        FeedbackRight.SuspendedUntil(right, second).Should().Be(second.AddMilliseconds(1).AddDays(90));
        (await ReadAsync(UserId.Generate())).Should().BeNull();
    }

    /// <summary>A removal that says it is the first loses to one saved meanwhile, and leaves a single row (ENR-118).</summary>
    [Fact]
    public async Task ASecondFirstWarning_IsRefusedByTheKey()
    {
        var ana = UserId.Generate();
        await PublishedSessions.WarnAsync(_store, ana, CompletedAt);

        var again = () => PublishedSessions.WarnAsync(_store, ana, CompletedAt);

        await again.Should().ThrowAsync<Exception>();
        FeedbackRight.ActiveWarnings(await ReadAsync(ana), CompletedAt).Should().ContainSingle();
    }

    /// <summary>
    /// The row holds no other instant than those of the warnings and of the suspension. The one of its first save would lead
    /// from a removed answer that forgot its author to the member, long after the warning is erased (ADR 0225).
    /// </summary>
    [Fact]
    public async Task TheRow_DoesNotSayWhenItWasWritten()
    {
        await using var context = _store.OpenSession();

        context.Model.FindEntityType(typeof(FeedbackRight))!.GetProperties().Select(property => property.GetColumnName())
            .Should().BeEquivalentTo("MemberId", "SuspendedUntil", "RowVersion");
    }

    /// <summary>A ground nobody can name fails the read rather than reaching a member.</summary>
    [Fact]
    public async Task AStoredGroundTheDomainRefuses_FailsTheRead()
    {
        var ana = UserId.Generate();
        await PublishedSessions.WarnAsync(_store, ana, CompletedAt);
        var broken = """[{"DecidedAt":"2027-01-01T10:00:00+00:00","Ground":"LowRating"}]""";
        await _store.ExecuteAsync($"""UPDATE "FeedbackRight" SET "Warnings" = {broken}""");

        var read = () => ReadAsync(ana);

        await read.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// ENR-118. The enrollments of a suspended member say until when, for a survey that waits and for one they answered. The
    /// other participants read nothing of it, and it is gone at the exact end.
    /// </summary>
    [Fact]
    public async Task AnInvitation_SaysUntilWhenItsParticipantIsSuspended()
    {
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 2, CompletedAt);
        var ana = surveyed.Present[0];
        var end = CompletedAt.AddDays(5);
        await PublishedSessions.WarnAsync(_store, ana.Participant, end.AddDays(-92), end.AddDays(-91), end.AddDays(-90));

        (await UntilAsync(end.AddMilliseconds(-1))).Should().BeEquivalentTo(
            [(ana.Id.Value, (DateTimeOffset?)end, false), (surveyed.Present[1].Id.Value, null, true)]);
        (await UntilAsync(end)).Should().OnlyContain(invitation => invitation.Until == null && invitation.Asks);

        async Task<List<(Guid Enrollment, DateTimeOffset? Until, bool Asks)>> UntilAsync(DateTimeOffset now)
        {
            await using var context = _store.OpenSession();
            var invitations = await new FeedbackInvitationQuery(context).GetByTrainingSessionIdAsync(surveyed.Session.Id.Value, now);
            return [.. invitations.Values.Select(invitation => (invitation.EnrollmentId, invitation.SuspendedUntil, invitation.AsksForAnswer))];
        }
    }

    private async Task<FeedbackRight?> ReadAsync(UserId member)
    {
        await using var context = _store.OpenSession();
        return await new FeedbackRightRepository(context).GetByMemberAsync(member);
    }
}
