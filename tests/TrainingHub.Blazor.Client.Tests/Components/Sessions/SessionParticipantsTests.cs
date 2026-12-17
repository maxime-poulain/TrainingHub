using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>
/// Who enrolled in a session, one page at a time: the name, the seat, the days followed from the
/// other seat and the day of enrollment, in the trainer's words.
/// </summary>
public sealed class SessionParticipantsTests : ComponentTest
{
    private static readonly Guid SessionId = Guid.CreateVersion7();

    private readonly Mock<ITrainingSessionClient> _sessions = new();

    /// <summary>Registers the session client.</summary>
    public SessionParticipantsTests() => Services.AddSingleton(_sessions.Object);

    /// <summary>
    /// Each participant reads by name, seat and day; an account with no name on record still reads
    /// as a participant.
    /// </summary>
    [Fact]
    public void EachParticipant_ReadsByNameSeatAndDay()
    {
        Answering(page: 1, APage(1, totalCount: 2, totalPages: 1,
            AParticipant("Ada", "Lovelace", "Onsite"),
            AParticipant(null, null, "Remote")));

        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));

        roster.WaitForAssertion(() => roster.FindAll(".th-participant-name").Should().HaveCount(2));
        roster.FindAll(".th-participant-name").Select(cell => cell.TextContent.Trim()).Should().Equal("Ada Lovelace", "A member");
        roster.FindAll(".th-participant-seat").Select(cell => cell.TextContent.Trim()).Should().Equal("On site", "Remote");
        roster.FindAll(".th-participant-enrolled").Should().OnlyContain(cell => cell.TextContent.Contains("2027"));
        roster.Find(".th-participants-count").TextContent.Trim().Should().Be("Enrolled: 2");
        roster.FindAll(".th-participants-pages").Should().BeEmpty();
    }

    /// <summary>
    /// A participant who changed seat for a day reads the seat enrolled in, then each such day
    /// with the seat held for it, the earliest first; a day the roster was not handed is left out
    /// rather than written without its date (ADR 0142).
    /// </summary>
    [Fact]
    public void ASeatChangedForADay_IsNamedWithItsDay()
    {
        var first = ADay(new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero));
        var second = ADay(new DateTimeOffset(2027, 3, 16, 8, 0, 0, TimeSpan.Zero));
        var ada = AParticipant("Ada", "Lovelace", "Onsite");
        ada.ChangedSeats =
        [
            new ParticipantSeatHttpResponse { TrainingOccurrenceId = second.Id, Seat = "Remote" },
            new ParticipantSeatHttpResponse { TrainingOccurrenceId = Guid.CreateVersion7(), Seat = "Remote" }
        ];
        var grace = AParticipant("Grace", "Hopper", "Remote");
        grace.ChangedSeats =
        [
            new ParticipantSeatHttpResponse { TrainingOccurrenceId = second.Id, Seat = "Onsite" },
            new ParticipantSeatHttpResponse { TrainingOccurrenceId = first.Id, Seat = "Onsite" }
        ];
        Answering(page: 1, APage(1, totalCount: 2, totalPages: 1, ada, grace));

        var roster = Render<SessionParticipants>(parameters => parameters
            .Add(view => view.TrainingSessionId, SessionId)
            .Add(view => view.Occurrences, [second, first]));

        roster.WaitForAssertion(() => roster.FindAll(".th-participant-enrolled-seat").Select(seat => seat.TextContent.Trim())
            .Should().Equal("On site", "Remote"));
        roster.FindAll(".th-participant-day-seat").Select(line => line.TextContent.Trim()).Should().Equal(
            $"Remote on {SessionTimes.Day(second.StartsAt)}",
            $"On site on {SessionTimes.Day(first.StartsAt)}",
            $"On site on {SessionTimes.Day(second.StartsAt)}");
    }

    /// <summary>A roster longer than a page offers the next one, and reads it when asked.</summary>
    [Fact]
    public async Task ALongRoster_OffersTheNextPage_AndReadsItWhenAsked()
    {
        Answering(page: 1, APage(1, totalCount: 21, totalPages: 2, AParticipant("Ada", "Lovelace", "Onsite")));
        Answering(page: 2, APage(2, totalCount: 21, totalPages: 2, AParticipant("Grace", "Hopper", "Remote")));
        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));
        roster.WaitForAssertion(() => roster.FindAll(".th-participants-pages").Should().ContainSingle());

        await roster.InvokeAsync(() => roster.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));

        roster.WaitForAssertion(() => roster.Find(".th-participant-name").TextContent.Trim().Should().Be("Grace Hopper"));
    }

    /// <summary>A session nobody enrolled in says so rather than showing an empty table.</summary>
    [Fact]
    public void NobodyEnrolled_SaysSo()
    {
        Answering(page: 1, APage(1, totalCount: 0, totalPages: 0));

        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));

        roster.WaitForAssertion(() => roster.Find(".th-participants-empty").TextContent.Trim().Should().Be("Nobody has enrolled yet."));
        roster.FindAll(".th-participants").Should().BeEmpty();
    }

    /// <summary>A roster that could not be read says so in one sentence.</summary>
    [Fact]
    public void AnUnreadableRoster_SaysSo()
    {
        _sessions
            .Setup(client => client.GetTrainingSessionParticipantsAsync(SessionId, 1, It.IsAny<int?>()))
            .ThrowsAsync(new HttpRequestException("down"));

        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));

        roster.WaitForAssertion(() => roster.Find(".th-participants-failed").TextContent.Trim()
            .Should().Be("The participants could not be loaded. Try again in a moment."));
    }

    private void Answering(int page, PagedHttpResponseOfSessionParticipantHttpResponse answer) =>
        _sessions.Setup(client => client.GetTrainingSessionParticipantsAsync(SessionId, page, It.IsAny<int?>())).ReturnsAsync(answer);

    private static PagedHttpResponseOfSessionParticipantHttpResponse APage(
        int page, int totalCount, int totalPages, params SessionParticipantHttpResponse[] items) =>
        new()
        {
            Items = [.. items],
            Page = page,
            PageSize = 20,
            TotalCount = totalCount,
            TotalPages = totalPages,
            HasNextPage = page < totalPages,
            HasPreviousPage = page > 1
        };

    private static TrainingOccurrenceHttpResponse ADay(DateTimeOffset startsAt) => new()
    {
        Id = Guid.CreateVersion7(),
        StartsAt = startsAt,
        EndsAt = startsAt.AddHours(3)
    };

    private static SessionParticipantHttpResponse AParticipant(string? firstname, string? lastname, string seat) => new()
    {
        EnrollmentId = Guid.CreateVersion7(),
        Firstname = firstname,
        Lastname = lastname,
        Seat = seat,
        EnrolledAt = new DateTimeOffset(2027, 2, 1, 10, 0, 0, TimeSpan.Zero)
    };
}
