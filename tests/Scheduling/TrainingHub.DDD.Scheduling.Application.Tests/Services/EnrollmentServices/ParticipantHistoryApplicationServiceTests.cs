using AwesomeAssertions;
using Moq;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.EnrollmentServices;

/// <summary>Trainer reads through the layered service and the actual Scheduling repository.</summary>
public sealed class ParticipantHistoryApplicationServiceTests(AttendanceLookupFixture fixture)
    : IClassFixture<AttendanceLookupFixture>
{
    /// <summary>Three namesakes enrolled twice and one never enrolled. Only two have marks.</summary>
    [Fact]
    public async Task SearchCountsEnrolledNamesakesWithoutRequiringAMark()
    {
        await using var context = fixture.Store.OpenSession();
        var service = new ParticipantHistoryApplicationService(
            new ParticipantHistoryRepository(context), fixture.Accounts, fixture.Names, fixture.Authors, fixture, fixture);

        var pageResult = await service.SearchParticipantsAsync(
            " Ada ", "Lovelace", new PageRequest { Page = 2, PageSize = 1 });

        pageResult.TotalCount.Should().Be(3);
        pageResult.Items.Should().ContainSingle().Which.ParticipantId.Should().Be(fixture.Participant.Value);
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    /// <summary>Access ends at each UTC anniversary even if the worker has never run.</summary>
    [Theory]
    [InlineData(0, 1, 3)]
    [InlineData(12, 0, 3)]
    [InlineData(24, 0, 0)]
    public async Task HistoryExpiresBeforeEnrollmentSearch(int months, int assessments, int participants)
    {
        await using var context = fixture.Store.OpenSession();
        var instant = months == 0 ? Moments.ScheduleIn(31).EndsAt.AddMinutes(2)
            : Moments.ScheduleIn(months == 24 ? 31 : 30).EndsAt.AddMonths(months);
        var clock = new At(instant);
        var service = new ParticipantHistoryApplicationService(
            new ParticipantHistoryRepository(context), fixture.Accounts, fixture.Names, fixture.Authors, fixture, clock);

        var searchResult = await service.SearchParticipantsAsync("Ada", "Lovelace", new PageRequest());
        var historyResult = await service.GetParticipantHistoryAsync(fixture.Participant.Value, new PageRequest());

        searchResult.TotalCount.Should().Be(participants);
        historyResult.TotalCount.Should().Be(assessments);
        if (assessments > 0)
        {
            historyResult.Items.Should().ContainSingle().Which.IsProvisional.Should().BeTrue();
        }
    }

    /// <summary>One refusal qualifies a participant for search for two years and history for one.</summary>
    [Fact]
    public async Task RefusalExpiresBeforeEnrollmentSearch()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, _) = Sessions.Published();
        var enrollment = PublishedSessions.Enroll(session, fixture.Participant);
        var refusedAt = Moments.Now.AddDays(1);
        var motive = ConductMotive.Create("Other", "Explain the decision").ShouldBeSuccess();
        EnrollmentDomainService.Refuse(session, enrollment, motive, refusedAt).ShouldBeSuccess();
        await using (var write = store.OpenSession())
        {
            write.TrainingSessions.Add(session);
            write.Enrollments.Add(enrollment);
            await new SchedulingUnitOfWork(write).SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var expiry = refusedAt.AddMonths(12);
        var history = await AtTime(expiry.AddTicks(-1)).GetParticipantHistoryAsync(fixture.Participant.Value, new PageRequest());
        var entry = history.Items.Should().ContainSingle().Which;
        entry.RefusalMotive.Should().Be("Other");
        entry.RefusalExplanation.Should().Be("Explain the decision");
        entry.RecordedAt.Should().Be(refusedAt);
        entry.Score.Should().BeNull();
        entry.Comment.Should().BeNull();
        entry.Motives.Should().BeEmpty();
        entry.IsProvisional.Should().BeFalse();

        var expired = await AtTime(expiry).GetParticipantHistoryAsync(fixture.Participant.Value, new PageRequest());
        expired.TotalCount.Should().Be(0);
        var search = await AtTime(expiry).SearchParticipantsAsync("Ada", "Lovelace", new PageRequest());
        search.Items.Should().ContainSingle().Which.ParticipantId.Should().Be(fixture.Participant.Value);
        var forgotten = await AtTime(refusedAt.AddMonths(24)).SearchParticipantsAsync("Ada", "Lovelace", new PageRequest());
        forgotten.TotalCount.Should().Be(0);
        read.ChangeTracker.Entries().Should().BeEmpty();

        ParticipantHistoryApplicationService AtTime(DateTimeOffset now)
            => new(new ParticipantHistoryRepository(read), fixture.Accounts, fixture.Names, fixture.Authors, fixture, new At(now));
    }

    /// <summary>A deleted trainer and training leave no stale names on an otherwise eligible assessment.</summary>
    [Fact]
    public async Task HistoryDoesNotReconstructMissingCatalogDetails()
    {
        await using var context = fixture.Store.OpenSession();
        var authors = new Mock<ITrainerAccountQuery>(MockBehavior.Strict);
        authors.Setup(query => query.FindAccountIdsAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, Guid>());
        var titles = new Mock<ITrainingTitleQuery>(MockBehavior.Strict);
        titles.Setup(query => query.FindTitlesAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());
        var service = new ParticipantHistoryApplicationService(
            new ParticipantHistoryRepository(context), fixture.Accounts, fixture.Names, authors.Object, titles.Object, fixture);

        var historyResult = await service.GetParticipantHistoryAsync(fixture.Participant.Value, new PageRequest());

        var entry = historyResult.Items.Should().ContainSingle().Which;
        entry.Author.Should().BeNull();
        entry.TrainingTitle.Should().BeNull();
        entry.Score.Should().Be(2);
    }

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
