using AwesomeAssertions;
using Moq;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Lookup;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.Lookup;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>Administrative attendance queries through their own handlers.</summary>
public sealed class AttendanceLookupHandlerTests(AttendanceLookupFixture fixture)
    : IClassFixture<AttendanceLookupFixture>
{
    /// <summary>A saved identifier cannot expose marks after account erasure.</summary>
    [Fact]
    public async Task ErasedAccountHidesExistingMarksById()
    {
        await using var context = fixture.Store.OpenSession();
        var accounts = new Mock<IAccountSearch>(MockBehavior.Strict);
        accounts.Setup(search => search.ExistsAsync(fixture.Participant.Value, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var handler = new GetAttendanceMarksByParticipantIdQueryHandler(context, accounts.Object, fixture, fixture);

        var pageResult = await handler.Handle(
            new GetAttendanceMarksByParticipantIdQuery { ParticipantId = fixture.Participant.Value }, CancellationToken.None);

        pageResult.TotalCount.Should().Be(0);
        pageResult.Items.Should().BeEmpty();
    }

    /// <summary>Neither a first name nor a last name alone identifies a match.</summary>
    [Theory]
    [InlineData("Ada", "Byron")]
    [InlineData("Grace", "Lovelace")]
    public async Task SearchRequiresBothNamesToMatch(string first, string last)
    {
        await using var context = fixture.Store.OpenSession();
        var handler = new SearchAttendanceParticipantsQueryHandler(context, fixture.Accounts, fixture);

        var pageResult = await handler.Handle(
            new SearchAttendanceParticipantsQuery { Firstname = first, Lastname = last }, CancellationToken.None);

        pageResult.TotalCount.Should().Be(0);
    }

    /// <summary>A namesake's attendance never appears in the selected participant's page.</summary>
    [Fact]
    public async Task SearchThenReadTheSelectedParticipantsOlderDay()
    {
        await using var context = fixture.Store.OpenSession();
        var search = new SearchAttendanceParticipantsQueryHandler(context, fixture.Accounts, fixture);
        var marks = new GetAttendanceMarksByParticipantIdQueryHandler(context, fixture.Accounts, fixture, fixture);

        var participantsResult = await search.Handle(
            new SearchAttendanceParticipantsQuery { Firstname = "Ada", Lastname = "Lovelace" }, CancellationToken.None);
        participantsResult.Items.Select(item => item.Email).Should().Equal("c-participant@example.org", "d-namesake@example.org");
        var pageResult = await marks.Handle(new GetAttendanceMarksByParticipantIdQuery
        {
            ParticipantId = participantsResult.Items[0].ParticipantId,
            Paging = new PageRequest { Page = 2, PageSize = 1 }
        }, CancellationToken.None);

        pageResult.TotalCount.Should().Be(2);
        pageResult.Items.Should().ContainSingle().Which.Mark.Should().Be("Late");
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    /// <summary>Teaching time review projects only timing information without tracking the sheet.</summary>
    [Fact]
    public async Task ReviewProjectsAnUnmarkedPresumptionByDate()
    {
        var day = await fixture.AddPresumedDayAsync();
        await using var context = fixture.Store.OpenSession();
        var handler = new GetTeachingTimesByDayQueryHandler(context, fixture);
        var pageResult = await handler.Handle(new GetTeachingTimesByDayQuery { Day = day }, CancellationToken.None);

        var occurrence = pageResult.Items.Should().ContainSingle().Which;
        occurrence.Kind.Should().Be("PresumedGiven");
        occurrence.TaughtMinutes.Should().BeNull();
        occurrence.TrainingTitle.Should().Be("Design");
        context.ChangeTracker.Entries().Should().BeEmpty();
    }
}
