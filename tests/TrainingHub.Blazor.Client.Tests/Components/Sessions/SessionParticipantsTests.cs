using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>
/// Who enrolled in a session, one page at a time: the name, the seat and the day of enrollment, in
/// the trainer's words.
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

    private static SessionParticipantHttpResponse AParticipant(string? firstname, string? lastname, string seat) => new()
    {
        EnrollmentId = Guid.CreateVersion7(),
        Firstname = firstname,
        Lastname = lastname,
        Seat = seat,
        EnrolledAt = new DateTimeOffset(2027, 2, 1, 10, 0, 0, TimeSpan.Zero)
    };
}
