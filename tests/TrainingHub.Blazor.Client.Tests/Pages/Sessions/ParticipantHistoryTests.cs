using System.Globalization;
using System.Reflection;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Extensions;
using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.Blazor.Client.Infrastructure;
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

    /// <summary>Both routes require a trainer claim and the policy that excludes administrators.</summary>
    [Fact]
    public void TheHistoryPageRequiresTheTrainerAndMemberPolicies() =>
        typeof(ParticipantHistory).GetCustomAttributes<AuthorizeAttribute>().Select(attribute => attribute.Policy)
            .Should().Contain(SessionPolicies.Trainer).And.Contain(SessionPolicies.Member);

    /// <summary>The alert links directly to the participant even if the last negative entry has since expired.</summary>
    [Fact]
    public void TheAlertLinkReadsCurrentHistoryWithoutANameSearch()
    {
        Services.AddSingleton(Mock.Of<IBffSessionClient>());
        Services.AddSingleton(Mock.Of<IAuthenticationStateNotifier>());
        var authorization = this.AddAuthorization();
        authorization.SetAuthorized("Alan Turing");
        authorization.SetPolicies(SessionPolicies.Trainer, SessionPolicies.Member);
        _history.Setup(client => client.GetParticipantHistoryAsync(_participantId, 1, null)).ReturnsAsync(Entries());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/participants/{_participantId}/history");

        var page = Render<Routes>();

        page.WaitForAssertion(() => page.FindAll(".th-history-empty").Should().ContainSingle());
        page.Find(".th-history-back").GetAttribute("href").Should().Be("/participants");
        _history.Verify(client => client.GetParticipantHistoryAsync(_participantId, 1, null), Times.Once);
        _history.VerifyNoOtherCalls();
    }

    /// <summary>A trainer has to supply both names before a search can run.</summary>
    [Fact]
    public async Task SearchRequiresBothNamesAndLinksOnlyByIdentifier()
    {
        var next = Guid.CreateVersion7();
        _history.Setup(client => client.SearchEnrolledParticipantsAsync("Ada", "Lovelace", 1, null))
            .ReturnsAsync(Match(_participantId, 1));
        _history.Setup(client => client.SearchEnrolledParticipantsAsync("Ada", "Lovelace", 2, null))
            .ReturnsAsync(Match(next, 2));
        var page = Render<ParticipantHistory>();
        await TypeAsync(page, 0, " Lovelace ");
        await TypeAsync(page, 1, " ");
        page.Find(".th-history-search").HasAttribute("disabled").Should().BeTrue();
        await PressEnterAsync(page);
        _history.VerifyNoOtherCalls();

        await TypeAsync(page, 1, "Ada ");
        await PressEnterAsync(page);

        page.Find(".th-history-count").TextContent.Should().Contain("Participants found: 2");
        page.Find(".th-history-open").GetAttribute("href").Should().Be($"/participants/{_participantId}/history");
        page.Find(".th-history-match").TextContent.Should().Contain("Result 1");
        await NextAsync(page);
        page.Find(".th-history-open").GetAttribute("href").Should().Be($"/participants/{next}/history");
        page.Find(".th-history-match").TextContent.Should().Contain("Result 2");
        await TypeAsync(page, 1, "Anne");
        page.FindAll(".th-history-open").Should().BeEmpty();
        page.FindAll(".th-history-pages").Should().BeEmpty();
    }

    /// <summary>A trainer reads another trainer's refusal as plain text and returns to fresh search results.</summary>
    [Fact]
    public async Task BackToSearchRefreshesTheSamePageWithoutKeepingAnAssessment()
    {
        var authorization = this.AddAuthorization();
        authorization.SetAuthorized("Alan Turing");
        authorization.SetPolicies(SessionPolicies.Trainer, SessionPolicies.Member);
        const string explanation = "See the <strong>résumé & references</strong>.";
        _history.Setup(client => client.SearchEnrolledParticipantsAsync("Ada", "Lovelace", 1, null))
            .ReturnsAsync(Match(Guid.CreateVersion7(), 1));
        _history.SetupSequence(client => client.SearchEnrolledParticipantsAsync("Ada", "Lovelace", 2, null))
            .ReturnsAsync(Match(_participantId, 2))
            .ReturnsAsync(new PagedHttpResponseOfEnrolledParticipantHttpResponse { Page = 2 });
        _history.Setup(client => client.GetParticipantHistoryAsync(_participantId, 1, null))
            .ReturnsAsync(Entries(Evaluation(), Refusal("Other", explanation)));
        var page = Render<ParticipantHistory>();
        await TypeAsync(page, 0, "Lovelace");
        await TypeAsync(page, 1, "Ada");
        page.Find(".th-history-search").Click();
        await NextAsync(page);

        page.Find(".th-history-open").GetAttribute("href").Should().Be($"/participants/{_participantId}/history");
        page.Render(parameters => parameters.Add(view => view.ParticipantId, _participantId));
        page.Find(".th-history-comment").TextContent.Should().Contain("Revise proofs.");
        page.FindAll(".th-history-author")[1].TextContent.Should().Contain("Katherine Johnson");
        page.Find(".th-history-refusal").TextContent.Should().Be("Other");
        page.Find(".th-history-explanation").TextContent.Should().Be(explanation);
        page.FindAll(".th-history-explanation strong").Should().BeEmpty();
        page.Find(".th-history-back").GetAttribute("href").Should().Be("/participants");
        page.Render(parameters => parameters.Add(view => view.ParticipantId, null));

        page.FindAll(".th-history-no-match").Should().ContainSingle();
        page.FindAll(".th-history-entry").Should().BeEmpty();
        page.Find(".th-history").TextContent.Should().NotContain("Revise proofs.")
            .And.NotContain(explanation).And.NotContain("Katherine Johnson");
        page.FindComponents<MudTextField<string>>()[0].Instance.GetState(field => field.Value).Should().Be("Lovelace");
        _history.Verify(client => client.SearchEnrolledParticipantsAsync("Ada", "Lovelace", 2, null), Times.Exactly(2));
    }

    /// <summary>Changing a name makes the pending search obsolete, even if it fails after the next search.</summary>
    [Fact]
    public async Task EditingANameInvalidatesAPendingSearch()
    {
        var pending = new TaskCompletionSource<PagedHttpResponseOfEnrolledParticipantHttpResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _history.Setup(client => client.SearchEnrolledParticipantsAsync("Ada", "Lovelace", 1, null)).Returns(pending.Task);
        _history.Setup(client => client.SearchEnrolledParticipantsAsync("Anne", "Lovelace", 1, null))
            .ReturnsAsync(new PagedHttpResponseOfEnrolledParticipantHttpResponse { Page = 1 });
        var page = Render<ParticipantHistory>();
        await TypeAsync(page, 0, "Lovelace");
        await TypeAsync(page, 1, "Ada");
        var firstSearch = PressEnterAsync(page);
        page.WaitForAssertion(() => page.Find(".th-history-loading").TextContent.Should().Contain("Searching"));
        page.Find(".th-history-search").HasAttribute("disabled").Should().BeTrue();

        await TypeAsync(page, 1, "Anne");
        page.Find(".th-history-search").Click();
        pending.SetException(ApiExceptions.Unreachable());
        await firstSearch;

        page.FindAll(".th-history-no-match").Should().ContainSingle();
        page.FindAll(".th-history-error").Should().BeEmpty();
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
        final.TrainingTitle = null;
        final.Comment = null;
        final.Motives = [];
        const string explanation = "See the <strong>training agreement</strong>.";
        var refusal = Refusal("Other", explanation);
        _history.Setup(client => client.GetParticipantHistoryAsync(_participantId, 1, null))
            .ReturnsAsync(Entries(entry, final));
        _history.Setup(client => client.GetParticipantHistoryAsync(_participantId, 2, null))
            .ReturnsAsync(new PagedHttpResponseOfParticipantHistoryEntryHttpResponse
            {
                Page = 2,
                TotalPages = 2,
                TotalCount = 3,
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
        page.FindAll(".th-history-training")[1].TextContent.Should().Contain("Training unavailable");
        page.FindAll(".th-history-date")[0].TextContent.Should().Contain("11:00").And.Contain("Brussels time");
        page.FindAll(".th-history-notes").Should().ContainSingle();
        page.Markup.Should().Contain("Geometry").And.Contain("Revise proofs.");

        await NextAsync(page);

        page.Find(".th-history-title").TextContent.Should().Contain("Ada Lovelace");
        page.Find(".th-history-author").TextContent.Should().Contain("Katherine Johnson");
        page.Find(".th-history-training").TextContent.Should().Contain("Algebra");
        page.Find(".th-history-date").TextContent.Should().Contain("January").And.Contain("2026").And.Contain("00:15");
        page.Find(".th-history-refusal").TextContent.Should().Be("Other");
        page.Find(".th-history-explanation").TextContent.Should().Be(explanation);
        page.FindAll(".th-history-comment").Should().BeEmpty();
        page.FindAll(".th-history-motives").Should().BeEmpty();
        page.FindAll(".th-history-grade").Should().BeEmpty();
        page.FindAll(".th-history-status").Should().BeEmpty();
    }

    /// <summary>A refusal displays only its own reason. Only Other can carry an explanation.</summary>
    [Theory]
    [InlineData("RepeatedAbsences", "Repeated absences")]
    [InlineData("UnknownMotive", "Reason unavailable")]
    public void RefusalHidesUnrelatedDetailsAndUnknownCodes(string motive, string label)
    {
        var refusal = Refusal(motive, "Unrelated explanation");
        refusal.AdditionalProperties["observation"] = "Private note";
        refusal.AdditionalProperties["email"] = "private@example.org";
        refusal.AdditionalProperties["mark"] = "Absent";
        _history.Setup(client => client.GetParticipantHistoryAsync(_participantId, 1, null))
            .ReturnsAsync(Entries(refusal));

        var page = Open();

        page.Find(".th-history-refusal").TextContent.Should().Be(label);
        page.FindAll(".th-history-explanation").Should().BeEmpty();
        page.Markup.Should().NotContain("Unrelated explanation").And.NotContain("Private note")
            .And.NotContain("private@example.org").And.NotContain("Absent").And.NotContain(motive);
    }

    /// <summary>When the last page disappears, a fresh read drops expired refusals and keeps the remaining grade.</summary>
    [Fact]
    public async Task HistoryReturnsToTheFirstPageWhenRecordsExpire()
    {
        _history.SetupSequence(client => client.GetParticipantHistoryAsync(_participantId, 1, null))
            .ReturnsAsync(Entries(Evaluation(), Refusal("Other", "Expired explanation")))
            .ReturnsAsync(Entries(Evaluation()));
        _history.Setup(client => client.GetParticipantHistoryAsync(_participantId, 2, null))
            .ReturnsAsync(new PagedHttpResponseOfParticipantHistoryEntryHttpResponse
            {
                Page = 2,
                TotalPages = 1,
                TotalCount = 1
            });
        var page = Open();
        page.Find(".th-history-count").TextContent.Should().Contain("History entries: 3");
        page.Find(".th-history-explanation").TextContent.Should().Be("Expired explanation");

        await NextAsync(page);

        page.Find(".th-history-count").TextContent.Should().Contain("History entries: 1");
        page.Find(".th-history-grade").TextContent.Should().Contain("0/10");
        page.Markup.Should().NotContain("Expired explanation").And.NotContain("Katherine Johnson");
        page.FindAll(".th-history-entry").Should().ContainSingle();
        page.FindAll(".th-history-pages").Should().BeEmpty();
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
        await page.InvokeAsync(() => pending.SetResult(Entries(Evaluation(), Refusal("Other", "Private explanation"))));
        page.WaitForState(() => page.RenderCount > renderCount);

        page.FindAll(".th-history-entry").Should().BeEmpty();
        page.Find(".th-history-empty").TextContent.Should().Contain("No evaluations or enrollment refusals");
        page.Markup.Should().NotContain("Lovelace").And.NotContain("Private explanation");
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

    /// <summary>An invalid link offers a way back without showing raw API data.</summary>
    [Fact]
    public void InvalidLinkLeadsBackToTheSearch()
    {
        _history.Setup(client => client.GetParticipantHistoryAsync(Guid.Empty, 1, null))
            .ThrowsAsync(ApiExceptions.Refused(400, "Private details"));

        var page = Render<ParticipantHistory>(parameters => parameters.Add(view => view.ParticipantId, Guid.Empty));

        page.Find(".th-history-error").TextContent.Should().Contain("link is invalid");
        page.Find(".th-history-back").GetAttribute("href").Should().Be("/participants");
        page.FindAll(".th-history-retry").Should().BeEmpty();
        page.Markup.Should().NotContain("Private details");
    }

    /// <summary>The same conduct motive reads alike on evaluations and refusals in every language.</summary>
    [Theory]
    [InlineData("en", "Provisional", "Disrupts others", "Enrollment refused", "Other")]
    [InlineData("fr", "Provisoire", "Perturbe les autres", "Inscription refusée", "Autre")]
    [InlineData("ru", "Предварительная", "Мешает другим", "Отказ в записи", "Другое")]
    public void HistoryUsesTheReadersLanguage(string culture, string status, string motive, string refused, string other)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            _history.Setup(client => client.GetParticipantHistoryAsync(_participantId, 1, null))
                .ReturnsAsync(Entries(Evaluation(), Refusal("DisturbsOthers"), Refusal("Other", "Check the agreement.")));

            var page = Open();

            page.Find(".th-history-status").TextContent.Should().Contain(status);
            page.Find(".th-history-motives").TextContent.Should().Contain(motive);
            page.FindAll(".th-history-refused").Select(label => label.TextContent).Should().Equal(refused, refused);
            page.FindAll(".th-history-refusal").Select(reason => reason.TextContent).Should().Equal(motive, other);
            page.Find(".th-history-explanation").TextContent.Should().Be("Check the agreement.");
            page.FindAll(".th-history-grade").Should().ContainSingle();
            page.FindAll(".th-history-status").Should().ContainSingle();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private static PagedHttpResponseOfEnrolledParticipantHttpResponse Match(Guid id, int page) =>
        new()
        {
            Page = page,
            PageSize = 1,
            TotalPages = 2,
            TotalCount = 2,
            Items = [new EnrolledParticipantHttpResponse { ParticipantId = id, Firstname = "Ada", Lastname = "Lovelace" }]
        };

    private IRenderedComponent<ParticipantHistory> Open() =>
        Render<ParticipantHistory>(parameters => parameters.Add(view => view.ParticipantId, _participantId));

    private static Task TypeAsync(IRenderedComponent<ParticipantHistory> page, int index, string value) =>
        page.InvokeAsync(() => page.FindComponents<MudTextField<string>>()[index].Instance.ValueChanged.InvokeAsync(value));

    private static Task NextAsync(IRenderedComponent<ParticipantHistory> page) =>
        page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));

    private static PagedHttpResponseOfParticipantHistoryEntryHttpResponse Entries(
        params ParticipantHistoryEntryHttpResponse[] entries) =>
        new()
        {
            Items = [.. entries],
            Page = 1,
            TotalCount = entries.Length == 2 ? 3 : entries.Length,
            TotalPages = entries.Length == 2 ? 2 : 1
        };

    private static ParticipantHistoryEntryHttpResponse Refusal(string motive, string? explanation = null) =>
        new()
        {
            ParticipantFirstname = "Ada",
            ParticipantLastname = "Lovelace",
            TrainerFirstname = "Katherine",
            TrainerLastname = "Johnson",
            TrainingTitle = "Algebra",
            RecordedAt = new DateTimeOffset(2025, 12, 31, 23, 15, 0, TimeSpan.Zero),
            RefusalMotive = motive,
            RefusalExplanation = explanation
        };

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
