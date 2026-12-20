using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Pages.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Sessions;

/// <summary>Trainer access to participant history through a name search or a direct link.</summary>
public sealed class ParticipantHistoryTests : ComponentTest
{
    private readonly Mock<IParticipantHistoryClient> _history = new();
    private readonly Guid _participantId = Guid.CreateVersion7();

    /// <summary>Give each page its own history client.</summary>
    public ParticipantHistoryTests() => Services.AddSingleton(_history.Object);

    /// <summary>A trainer has to supply both names before a search can run.</summary>
    [Fact]
    public async Task SearchRequiresBothNamesAndLinksOnlyByIdentifier()
    {
        _history.Setup(client => client.SearchEnrolledParticipantsAsync("Ada", "Lovelace", 1, null))
            .ReturnsAsync(new PagedHttpResponseOfEnrolledParticipantHttpResponse
            {
                Page = 1,
                TotalPages = 2,
                Items = [new EnrolledParticipantHttpResponse
                {
                    ParticipantId = _participantId, Firstname = "Ada", Lastname = "Lovelace"
                }]
            });
        _history.Setup(client => client.SearchEnrolledParticipantsAsync("Ada", "Lovelace", 2, null))
            .ReturnsAsync(new PagedHttpResponseOfEnrolledParticipantHttpResponse { Page = 2, TotalPages = 2 });
        var page = Render<ParticipantHistory>();
        await TypeAsync(page, 0, " Lovelace ");
        page.Find(".th-history-search").HasAttribute("disabled").Should().BeTrue();
        _history.VerifyNoOtherCalls();

        await TypeAsync(page, 1, "Ada ");
        page.Find(".th-history-search").Click();

        page.Find(".th-history-open").GetAttribute("href").Should().Be($"/participants/{_participantId}/history");
        await NextAsync(page);
        page.FindAll(".th-history-no-match").Should().ContainSingle();
        await TypeAsync(page, 1, "Anne");
        page.FindAll(".th-history-no-match").Should().BeEmpty();
    }

    /// <summary>Opening a direct link shows the current author and distinguishes provisional and final evaluations.</summary>
    [Fact]
    public async Task HistoryShowsTheAuthorScoreAndMotivesThenPagesToARefusal()
    {
        var entry = Evaluation();
        var final = Evaluation();
        final.IsProvisional = false;
        final.TrainerFirstname = null;
        final.TrainerLastname = null;
        var refusal = new ParticipantHistoryEntryHttpResponse
        {
            ParticipantFirstname = "Ada",
            ParticipantLastname = "Lovelace",
            TrainingTitle = "Algebra",
            RecordedAt = entry.RecordedAt,
            RefusalMotive = "Other",
            RefusalExplanation = "See the training agreement."
        };
        _history.Setup(client => client.GetParticipantHistoryAsync(_participantId, 1, null))
            .ReturnsAsync(Entries(entry, final));
        _history.Setup(client => client.GetParticipantHistoryAsync(_participantId, 2, null))
            .ReturnsAsync(new PagedHttpResponseOfParticipantHistoryEntryHttpResponse
            {
                Page = 2,
                TotalPages = 2,
                Items = [refusal]
            });

        var page = Open();

        page.Find(".th-history-title").TextContent.Should().Contain("Ada Lovelace");
        page.FindAll(".th-history-author")[0].TextContent.Should().Contain("Grace Hopper");
        page.FindAll(".th-history-author")[1].TextContent.Should().Contain("Trainer name unavailable");
        page.FindAll(".th-history-status")[0].TextContent.Should().Contain("Provisional");
        page.FindAll(".th-history-status")[1].TextContent.Should().Contain("Final");
        page.FindAll(".th-history-grade")[0].TextContent.Should().Contain("0/10");
        page.FindAll(".th-history-motives")[0].TextContent.Should().Contain("Disrupts others");
        page.Markup.Should().Contain("Geometry").And.Contain("Revise proofs.");

        await NextAsync(page);

        page.Find(".th-history-refusal").TextContent.Should().Contain("Other");
        page.Markup.Should().Contain("See the training agreement.").And.NotContain("Revise proofs.");
        page.FindAll(".th-history-grade").Should().BeEmpty();
        page.FindAll(".th-history-status").Should().BeEmpty();
    }

    /// <summary>Moving to another participant discards an outstanding response for the first participant.</summary>
    [Fact]
    public async Task LateResponseCannotRevealAnotherParticipantsHistory()
    {
        var pending = new TaskCompletionSource<PagedHttpResponseOfParticipantHistoryEntryHttpResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var next = Guid.CreateVersion7();
        _history.Setup(client => client.GetParticipantHistoryAsync(_participantId, 1, null)).Returns(pending.Task);
        _history.Setup(client => client.GetParticipantHistoryAsync(next, 1, null)).ReturnsAsync(Entries());
        var page = Open();
        page.FindAll(".th-history-loading").Should().ContainSingle();

        page.Render(parameters => parameters.Add(view => view.ParticipantId, next));
        page.WaitForAssertion(() => page.FindAll(".th-history-empty").Should().ContainSingle());
        var renderCount = page.RenderCount;
        await page.InvokeAsync(() => pending.SetResult(Entries(Evaluation())));
        page.WaitForState(() => page.RenderCount > renderCount);

        page.FindAll(".th-history-entry").Should().BeEmpty();
        page.Markup.Should().NotContain("Lovelace");
    }

    /// <summary>Retry a failed read without disclosing any private response detail or retrying access denial.</summary>
    [Fact]
    public void FailedReadCanBeRetriedUntilAccessIsDenied()
    {
        _history.SetupSequence(client => client.GetParticipantHistoryAsync(_participantId, 1, null))
            .ThrowsAsync(ApiExceptions.Unreachable())
            .ThrowsAsync(ApiExceptions.Refused(403, "Private details"));
        var page = Open();
        page.FindAll(".th-history-error").Should().ContainSingle();

        page.Find(".th-history-retry").Click();

        page.Find(".th-history-error").TextContent.Should().Contain("does not have access");
        page.FindAll(".th-history-retry").Should().BeEmpty();
        page.Markup.Should().NotContain("Private details");
    }

    private IRenderedComponent<ParticipantHistory> Open() =>
        Render<ParticipantHistory>(parameters => parameters.Add(view => view.ParticipantId, _participantId));

    private static Task TypeAsync(IRenderedComponent<ParticipantHistory> page, int index, string value) =>
        page.InvokeAsync(() => page.FindComponents<MudTextField<string>>()[index].Instance.ValueChanged.InvokeAsync(value));

    private static Task NextAsync(IRenderedComponent<ParticipantHistory> page) =>
        page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));

    private static PagedHttpResponseOfParticipantHistoryEntryHttpResponse Entries(
        params ParticipantHistoryEntryHttpResponse[] entries) =>
        new() { Items = [.. entries], Page = 1, TotalPages = entries.Length == 0 ? 0 : 2 };

    private static ParticipantHistoryEntryHttpResponse Evaluation() =>
        new()
        {
            ParticipantFirstname = "Ada",
            ParticipantLastname = "Lovelace",
            TrainerFirstname = "Grace",
            TrainerLastname = "Hopper",
            TrainingTitle = "Geometry",
            RecordedAt = new DateTimeOffset(2026, 8, 24, 9, 0, 0, TimeSpan.Zero),
            Score = 0,
            IsProvisional = true,
            Motives = ["DisturbsOthers"],
            Comment = "Revise proofs."
        };
}
