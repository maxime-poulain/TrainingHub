using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.History;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>Direct Scheduling queries for the trainer's participant history.</summary>
public sealed class ParticipantHistoryHandlerTests(AttendanceLookupFixture fixture)
    : IClassFixture<AttendanceLookupFixture>
{
    /// <summary>The participant was graded twice and later marked absent on the second day.</summary>
    [Fact]
    public async Task HistoryUsesTheLatestEligibleRevisionAndCurrentNames()
    {
        await using var context = fixture.Store.OpenSession();
        var search = new SearchEnrolledParticipantsQueryHandler(context, fixture.Accounts, fixture);
        var history = new GetParticipantHistoryByParticipantIdQueryHandler(
            context, fixture.Accounts, fixture.Names, fixture.Authors, fixture, fixture);

        var matchesResult = await search.Handle(
            new SearchEnrolledParticipantsQuery { Firstname = "Ada", Lastname = "Lovelace" }, CancellationToken.None);
        matchesResult.TotalCount.Should().Be(3);
        var pageResult = await history.Handle(new GetParticipantHistoryByParticipantIdQuery
        {
            ParticipantId = matchesResult.Items[1].ParticipantId,
            Paging = new PageRequest { PageSize = 1 }
        }, CancellationToken.None);

        pageResult.TotalCount.Should().Be(1);
        var entry = pageResult.Items.Should().ContainSingle().Which;
        entry.Score.Should().Be(2);
        entry.Comment.Should().Be("Review");
        entry.Motives.Should().Equal("NotActive");
        entry.TrainingTitle.Should().Be("Design");
        entry.IsProvisional.Should().BeFalse();
        entry.Participant.Firstname.Should().Be("Ada");
        entry.Participant.Lastname.Should().Be("Lovelace");
        entry.Author!.Firstname.Should().Be("Grace");
        entry.Author!.Lastname.Should().Be("Hopper");
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    /// <summary>Two sessions with two trainers give one participant two distinct entries, newest occurrence first.</summary>
    [Theory]
    [InlineData(1, 31)]
    [InlineData(2, 30)]
    public async Task HistoryPagesAcrossSessions(int page, int days)
    {
        await using var context = fixture.Store.OpenSession();
        var search = new SearchEnrolledParticipantsQueryHandler(context, fixture.Accounts, fixture);
        var matchesResult = await search.Handle(new SearchEnrolledParticipantsQuery
        {
            Firstname = "Ada",
            Lastname = "Lovelace",
            Paging = new PageRequest { Page = 3, PageSize = 1 }
        }, CancellationToken.None);
        var participant = matchesResult.Items.Should().ContainSingle().Which;
        var history = new GetParticipantHistoryByParticipantIdQueryHandler(
            context, fixture.Accounts, fixture.Names, fixture.Authors, fixture, fixture);

        var pageResult = await history.Handle(new GetParticipantHistoryByParticipantIdQuery
        {
            ParticipantId = participant.ParticipantId,
            Paging = new PageRequest { Page = page, PageSize = 1 }
        }, CancellationToken.None);

        pageResult.TotalCount.Should().Be(2);
        pageResult.TotalPages.Should().Be(2);
        var entry = pageResult.Items.Should().ContainSingle().Which;
        entry.RecordedAt.Should().Be(Moments.ScheduleIn(days).EndsAt);
        entry.Score.Should().Be(9);
        entry.RefusalMotive.Should().BeNull();
        entry.RefusalExplanation.Should().BeNull();
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    /// <summary>Refusals sort by decision time, then enrollment ID, ahead of a grade at the same occurrence start.</summary>
    [Fact]
    public async Task HistoryPagesRefusalsAndEvaluationsInOneStableOrder()
    {
        // Keep this test's additional refusals out of the other tests' shared database.
        await using var data = new AttendanceLookupFixture();
        await data.InitializeAsync();
        var start = Moments.ScheduleIn(30).StartsAt;
        await using (var write = data.Store.OpenSession())
        {
            var calendar = await write.TrainerCalendars.OrderBy(item => item.Id).FirstAsync();
            await RefuseAsync(2, data.Participant, start, "ArrivesLate");
            await RefuseAsync(1, data.Participant, start, "NotActive");
            await RefuseAsync(3, data.Participant, start.AddDays(-1), "RepeatedAbsences");
            await RefuseAsync(4, UserId.Generate(), start.AddDays(1), "DisturbsOthers");
            await new SchedulingUnitOfWork(write).SaveChangesAsync();

            async Task RefuseAsync(int id, UserId participant, DateTimeOffset when, string reason)
            {
                var session = PublishedSessions.Planned(calendar, days: 41 + id);
                var enrollment = (await EnrollmentDomainService.EnrollAsync(session,
                    EnrollmentId.Create(new Guid(id, 0, 0, new byte[8])), Sessions.Title, participant, null, DeliveryChoice.Onsite,
                    new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
                var motive = ConductMotive.Create(reason, null).ShouldBeSuccess();
                EnrollmentDomainService.Refuse(session, enrollment, motive, when).ShouldBeSuccess();
                write.TrainingSessions.Add(session);
                write.Enrollments.Add(enrollment);
            }
        }

        await using var read = data.Store.OpenSession(new RejectSessionLoads());
        var handler = new GetParticipantHistoryByParticipantIdQueryHandler(
            read, data.Accounts, data.Names, data.Authors, data, data);
        var first = await PageAsync(1);
        var second = await PageAsync(2);
        first.TotalCount.Should().Be(4);
        second.TotalCount.Should().Be(4);
        first.Items.Select(item => item.RefusalMotive).Should().Equal("NotActive", "ArrivesLate");
        first.Items.Should().OnlyContain(item => item.RecordedAt == start && !item.IsProvisional
            && item.Score == null && item.Comment == null && item.Motives.Count == 0 && item.RefusalExplanation == null);
        first.Items[0].Author!.Firstname.Should().Be("Grace");
        first.Items[0].Author!.Lastname.Should().Be("Hopper");
        first.Items[0].TrainingTitle.Should().Be("Design");
        second.Items[0].Score.Should().Be(2);
        second.Items[0].RecordedAt.Should().BeAfter(start);
        second.Items[0].RefusalMotive.Should().BeNull();
        second.Items[1].RefusalMotive.Should().Be("RepeatedAbsences");
        read.ChangeTracker.Entries().Should().BeEmpty();

        ValueTask<PagedResult<ParticipantHistoryEntryDto>> PageAsync(int page)
            => handler.Handle(new GetParticipantHistoryByParticipantIdQuery
            {
                ParticipantId = data.Participant.Value,
                Paging = new PageRequest { Page = page, PageSize = 2 }
            }, CancellationToken.None);
    }

    private sealed class RejectSessionLoads : IMaterializationInterceptor
    {
        public object InitializedInstance(MaterializationInterceptionData materializationData, object entity)
        {
            entity.Should().NotBeOfType<TrainingSession>();
            return entity;
        }
    }

    /// <summary>A saved identifier cannot bypass the account check.</summary>
    [Fact]
    public async Task ErasureClosesADirectHistoryLink()
    {
        await using var context = fixture.Store.OpenSession();
        var accounts = new Mock<IAccountSearch>(MockBehavior.Strict);
        accounts.Setup(search => search.ExistsAsync(fixture.Participant.Value, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var handler = new GetParticipantHistoryByParticipantIdQueryHandler(
            context, accounts.Object, fixture.Names, fixture.Authors, fixture, fixture);

        var pageResult = await handler.Handle(
            new GetParticipantHistoryByParticipantIdQuery { ParticipantId = fixture.Participant.Value }, CancellationToken.None);

        pageResult.TotalCount.Should().Be(0);
        pageResult.Items.Should().BeEmpty();
    }
}
