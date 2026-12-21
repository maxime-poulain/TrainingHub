using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>Each request runs with its own tracked session, just as at the two HTTP boundaries.</summary>
public class TrainerReplacementChangeTests
{
    private readonly Mock<ICurrentUserService> _user = new();
    private readonly Mock<IActiveTrainerAccountQuery> _trainers = new();
    private readonly Mock<IAccountVerificationQuery> _accounts = new();
    private readonly Mock<ITrainingTitleQuery> _titles = new();
    private readonly Mock<TimeProvider> _clock = new();

    /// <summary>An unrelated trainer sees no duties. The colleague can answer the invitation but cannot manage the session.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyTheInvitedColleague_CanAnswerAnAuthorizedRequest(bool administration)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var candidate = TrainerId.Generate();
        var account = UserId.Generate();
        var slot = session.Occurrences.Last();
        var request = new ReplacementProposalRequest(session.Id.Value, candidate.Value, [slot.Id.Value], null, null, null, true);
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now);
        _trainers.Setup(query => query.FindAsync(candidate.Value, It.IsAny<CancellationToken>())).ReturnsAsync(account.Value);
        _accounts.Setup(query => query.IsVerifiedAsync(account.Value, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [session.TrainingId.Value] = "Example" });
        _user.SetupGet(user => user.UserId).Returns(UserId.Generate().Value);
        _user.SetupGet(user => user.TrainerId).Returns(TrainerId.Generate().Value);
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.Add(session);
            seed.TrainerCalendars.Add(initial);
            await seed.SaveChangesAsync();
        }

        await using (var unrelated = store.OpenSession())
        {
            (await ReadAsync(unrelated, false)).Items.Should().BeEmpty();
            (await ProposeAsync(unrelated, request, false)).ShouldContainError(ErrorCodes.NotFound);
        }

        if (!administration)
        {
            _user.SetupGet(user => user.TrainerId).Returns(initial.Id.Value);
        }

        await using (var submit = store.OpenSession())
        {
            (await ProposeAsync(submit, request with { QualificationConfirmed = false }, administration))
                .ShouldBeFailure();
            (await ProposeAsync(submit, request, administration)).ShouldBeSuccess();
        }

        await using (var read = store.OpenSession())
        {
            var pending = (await ReadAsync(read, administration)).Items.Single();
            pending.Slots.Single(item => item.OccurrenceId == slot.Id.Value).InvitationId.Should().BeNull();
            var invitation = (await new TrainingSessionRepository(read).GetByIdAsync(session.Id))!.Replacements.Single();
            (await AcceptAsync(read, session.Id.Value, invitation.Id.Value))
                .ShouldContainError(ErrorCodes.NotFound);
        }

        _user.SetupGet(user => user.TrainerId).Returns(candidate.Value);
        _user.SetupGet(user => user.UserId).Returns(account.Value);
        await using (var accept = store.OpenSession())
        {
            var invitation = (await ReadAsync(accept, false)).Items.Single().Slots.Single();
            invitation.OccurrenceId.Should().Be(slot.Id.Value);
            (await AcceptAsync(accept, session.Id.Value, invitation.InvitationId!.Value))
                .ShouldBeSuccess();
        }

        await using var verify = store.OpenSession();
        var sessions = new TrainingSessionRepository(verify);
        (await OwnTrainingSessionChange.FindOwnAsync(sessions, candidate, session.Id.Value)).Should().BeNull();
        (await OwnTrainingSessionChange.FindTeachingAsync(sessions, candidate, session.Id.Value, slot.Id.Value, CancellationToken.None))
            .Should().NotBeNull();
        (await OwnTrainingSessionChange.FindTeachingAsync(sessions, initial.Id, session.Id.Value, slot.Id.Value, CancellationToken.None))
            .Should().BeNull();
        (await OwnTrainingSessionChange.FindTeachingAsync(sessions, candidate, session.Id.Value,
            session.Occurrences.First().Id.Value, CancellationToken.None)).Should().BeNull();
        var replacementView = (await ReadAsync(verify, false)).Items.Single();
        replacementView.Slots.Single().CanPropose.Should().BeFalse();
        replacementView.CanReviewParticipants.Should().BeFalse();
        _clock.Setup(clock => clock.GetUtcNow()).Returns(slot.Schedule.StartsAt);
        (await ReadAsync(verify, false)).Items.Single().CanReviewParticipants.Should().BeTrue();
        _clock.Setup(clock => clock.GetUtcNow()).Returns(slot.Schedule.EndsAt);
        (await ReadAsync(verify, false)).Items.Single().CanReviewParticipants.Should().BeFalse();
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now);
        _user.SetupGet(user => user.TrainerId).Returns(initial.Id.Value);
        var ownerView = (await ReadAsync(verify, false)).Items.Single();
        ownerView.Slots.Single(item => item.OccurrenceId == slot.Id.Value).CanPropose.Should().BeTrue();
    }

    /// <summary>A certain postponement affects one appointment without needing a candidate or another date.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PostponeWithoutDate_RestrictsTheOrganizerAndChecksTheOriginalTime(bool administration)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var slot = session.Occurrences.First();
        var request = new PostponeOccurrenceRequest(session.Id.Value, slot.Id.Value, slot.Schedule.StartsAt);
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now);
        _user.SetupGet(user => user.TrainerId).Returns(TrainerId.Generate().Value);
        _titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [session.TrainingId.Value] = "Example" });
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.Add(session);
            seed.TrainerCalendars.Add(initial);
            await seed.SaveChangesAsync();
        }

        await using (var unrelated = store.OpenSession())
        {
            (await PostponeAsync(unrelated, request, false)).ShouldContainError(ErrorCodes.NotFound);
        }

        if (!administration)
        {
            _user.SetupGet(user => user.TrainerId).Returns(initial.Id.Value);
        }

        await using (var submit = store.OpenSession())
        {
            var stale = request with { ExpectedStart = request.ExpectedStart.AddMinutes(1) };
            (await PostponeAsync(submit, stale, administration)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
            (await PostponeAsync(submit, request, administration)).ShouldBeSuccess();
        }

        await using var verify = store.OpenSession();
        var slots = (await ReadAsync(verify, administration)).Items.Single().Slots;
        var postponed = slots.Single(item => item.OccurrenceId == slot.Id.Value);
        postponed.Postponed.Should().BeTrue();
        postponed.CanPostpone.Should().BeFalse();
        postponed.CandidateId.Should().BeNull();
        slots.Single(item => item.OccurrenceId != slot.Id.Value).CanPostpone.Should().BeTrue();
        postponed.DaysPending.Should().Be(0);
        var deadline = Moments.Now.AddDays(administration ? 14 : 7);
        _clock.Setup(clock => clock.GetUtcNow()).Returns(deadline.AddTicks(-1));
        (await ReadAsync(verify, administration)).Items.Single().Slots.Should().NotContain(item => item.ReviewDue);
        _clock.Setup(clock => clock.GetUtcNow()).Returns(deadline);
        var due = (await ReadAsync(verify, administration)).Items.Single().Slots.Single(item => item.ReviewDue);
        due.OccurrenceId.Should().Be(slot.Id.Value);
        due.DaysPending.Should().Be(administration ? 14 : 7);

        var stored = await new TrainingSessionRepository(verify).GetByIdAsync(session.Id);
        stored!.Replacements.Should().BeEmpty();
        stored.Occurrences.Single(item => item.Id == slot.Id).PostponedAt.Should().Be(Moments.Now);
    }

    /// <summary>Declare the appointment impossible through the shared change or a host's use case.</summary>
    protected virtual Task<Result> PostponeAsync(SchedulingDbContext context, PostponeOccurrenceRequest request, bool administration)
        => Change(context).PostponeAsync(request, administration, CancellationToken.None);

    /// <summary>Propose through the shared change or a host's use case.</summary>
    protected virtual Task<Result> ProposeAsync(SchedulingDbContext context, ReplacementProposalRequest request, bool administration)
        => Change(context).ProposeAsync(request, administration, CancellationToken.None);

    /// <summary>Accept through the shared change or a host's use case.</summary>
    protected virtual Task<Result> AcceptAsync(SchedulingDbContext context, Guid sessionId, Guid invitationId)
        => Change(context).AnswerAsync(sessionId, invitationId, true, CancellationToken.None);

    /// <summary>Read through the shared query or a host's use case.</summary>
    protected virtual Task<PagedResult<ReplacementSessionDto>> ReadAsync(SchedulingDbContext context, bool administration)
        => Read(context).GetAsync(administration, new PageRequest(), CancellationToken.None);

    /// <summary>The request-scoped change and its repositories.</summary>
    protected TrainerReplacementChange Change(SchedulingDbContext context) => new(
        new TrainingSessionRepository(context), new TrainerCalendarRepository(context), new EnrollmentRepository(context),
        _trainers.Object, _accounts.Object, _user.Object, new SchedulingUnitOfWork(context), _clock.Object);

    /// <summary>The trainer's view at the test clock.</summary>
    protected ReplacementScheduleQuery Read(SchedulingDbContext context) =>
        new(context, _user.Object, _titles.Object, _clock.Object);
}
