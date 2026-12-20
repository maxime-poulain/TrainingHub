using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>Each request runs with its own tracked session, just as at the two HTTP boundaries.</summary>
public sealed class TrainerReplacementChangeTests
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
        var request = new ReplacementProposalRequest(session.Id.Value, candidate.Value, [slot.Id.Value], null, null, null);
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
            (await Read(unrelated).GetAsync(false, new PageRequest(), CancellationToken.None)).Items.Should().BeEmpty();
            (await Change(unrelated).ProposeAsync(request, false, CancellationToken.None)).ShouldContainError(ErrorCodes.NotFound);
        }

        if (!administration)
        {
            _user.SetupGet(user => user.TrainerId).Returns(initial.Id.Value);
        }

        await using (var submit = store.OpenSession())
        {
            (await Change(submit).ProposeAsync(request, administration, CancellationToken.None)).ShouldBeSuccess();
        }

        await using (var read = store.OpenSession())
        {
            var pending = (await Read(read).GetAsync(administration, new PageRequest(), CancellationToken.None)).Items.Single();
            pending.Slots.Single(item => item.OccurrenceId == slot.Id.Value).InvitationId.Should().BeNull();
            var invitation = (await new TrainingSessionRepository(read).GetByIdAsync(session.Id))!.Replacements.Single();
            (await Change(read).AnswerAsync(session.Id.Value, invitation.Id.Value, true, CancellationToken.None))
                .ShouldContainError(ErrorCodes.NotFound);
        }

        _user.SetupGet(user => user.TrainerId).Returns(candidate.Value);
        _user.SetupGet(user => user.UserId).Returns(account.Value);
        await using (var accept = store.OpenSession())
        {
            var invitation = (await Read(accept).GetAsync(false, new PageRequest(), CancellationToken.None)).Items.Single().Slots.Single();
            invitation.OccurrenceId.Should().Be(slot.Id.Value);
            (await Change(accept).AnswerAsync(session.Id.Value, invitation.InvitationId!.Value, true, CancellationToken.None))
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
    }

    private TrainerReplacementChange Change(SchedulingDbContext context) => new(
        new TrainingSessionRepository(context), new TrainerCalendarRepository(context), new EnrollmentRepository(context),
        _trainers.Object, _accounts.Object, _user.Object, new SchedulingUnitOfWork(context), _clock.Object);

    private ReplacementScheduleQuery Read(SchedulingDbContext context) =>
        new(context, _user.Object, _titles.Object, _clock.Object);
}
