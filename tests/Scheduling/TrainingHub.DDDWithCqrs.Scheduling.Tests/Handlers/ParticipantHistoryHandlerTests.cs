using AwesomeAssertions;
using Moq;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.History;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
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
