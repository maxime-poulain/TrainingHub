using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Extensions;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components;

/// <summary>The question a reader answers to report a comment, and what each refusal tells them (ADR 0222, ADR 0224).</summary>
public sealed class ReportCommentDialogTests : ComponentTest
{
    private static readonly PublicCommentHttpResponse Comment = new() { CommentId = Guid.NewGuid(), Text = "What an idiot." };

    private readonly Mock<ICommentReportClient> _reports = new();
    private int _readAgain;

    /// <summary>Registers the reports' client.</summary>
    public ReportCommentDialogTests() => Services.AddSingleton(_reports.Object);

    /// <summary>AC-ENR-106. The reader sees which comment they report and what follows, and has to choose a ground first.</summary>
    [Fact]
    public async Task Opened_TheDialogAsksForAGround()
    {
        var (dialog, _) = await OpenAsync();

        dialog.Find(".th-reported-comment").TextContent.Should().Be("What an idiot.");
        dialog.FindComponents<MudRadio<string>>().Select(radio => radio.Instance.GetState(x => x.Value)).Should().Equal("Insulting", "Discriminatory");
        dialog.FindAll(".th-report-notes li").Select(note => note.TextContent).Should().Equal(
            "A bad opinion or few stars are no reason to report a comment.",
            "An administrator reads the comment and decides. Until then, it stays on the page.",
            "The platform does not keep who reported it.");
        dialog.Find(".th-report-send").HasAttribute("disabled").Should().BeTrue();
    }

    /// <summary>AC-ENR-105. The report names the comment and its ground, and the dialog closes on it.</summary>
    /// <param name="ground">The ground chosen.</param>
    [Theory]
    [InlineData("Insulting")]
    [InlineData("Discriminatory")]
    public async Task Sending_ReportsTheCommentForTheChosenGround(string ground)
    {
        var (dialog, reported) = await OpenAsync();

        await SendAsync(dialog, ground);

        dialog.WaitForAssertion(() => reported.IsCompleted.Should().BeTrue());
        (await reported).Should().BeTrue();
        _reports.Verify(client => client.ReportCommentAsync(
            Comment.CommentId, It.Is<ReportCommentHttpRequest>(request => request.Ground == ground)), Times.Once);
        _readAgain.Should().Be(0);
    }

    /// <summary>Backing out reports nothing.</summary>
    [Fact]
    public async Task Leaving_ReportsNothing()
    {
        var (dialog, reported) = await OpenAsync();

        dialog.Find(".th-report-leave").Click();

        dialog.WaitForAssertion(() => reported.IsCompleted.Should().BeTrue());
        (await reported).Should().BeFalse();
        _reports.VerifyNoOtherCalls();
    }

    /// <summary>AC-ENR-107. A comment that is gone, or that an administrator kept, leaves nothing to send, and the page is read again.</summary>
    /// <param name="status">What the API answers.</param>
    /// <param name="sentence">What the reader is told.</param>
    [Theory]
    [InlineData(404, "This comment is no longer there.")]
    [InlineData(409, "An administrator already read this comment and decided to keep it.")]
    public async Task ACommentThatCannotBeReportedAnyMore_LeavesOnlyTheWayOut(int status, string sentence)
    {
        Refusing(status == 404 ? ApiExceptions.NotFound() : ApiExceptions.RefusedWithDomainErrors(status, sentence));
        var (dialog, reported) = await OpenAsync();

        await SendAsync(dialog, "Insulting");

        dialog.WaitForAssertion(() => dialog.Find(".th-report-refused").TextContent.Trim().Should().Be(sentence));
        dialog.FindAll(".th-report-send, .th-report-grounds").Should().BeEmpty();
        _readAgain.Should().Be(1);
        dialog.Find(".th-report-leave").TextContent.Trim().Should().Be("Close");
        dialog.Find(".th-report-leave").Click();
        dialog.WaitForAssertion(() => reported.IsCompleted.Should().BeTrue());
        (await reported).Should().BeFalse();
    }

    /// <summary>AC-ENR-108. Too many reports, or a failure, keep the choice on screen so that the reader can try again.</summary>
    /// <param name="status">What the API answers.</param>
    /// <param name="sentence">What the reader is told.</param>
    [Theory]
    [InlineData(429, "You reported many comments in a short time. Try again in fifteen minutes.")]
    [InlineData(503, "The report could not be sent. Try again in a moment.")]
    public async Task ARefusalThatPasses_LetsTheReaderTryAgain(int status, string sentence)
    {
        Refusing(ApiExceptions.Bare(status));
        var (dialog, reported) = await OpenAsync();

        await SendAsync(dialog, "Insulting");

        dialog.WaitForAssertion(() => dialog.Find(".th-report-refused").TextContent.Trim().Should().Be(sentence));
        _readAgain.Should().Be(0);
        _reports.Setup(client => client.ReportCommentAsync(It.IsAny<Guid>(), It.IsAny<ReportCommentHttpRequest>())).Returns(Task.CompletedTask);
        dialog.Find(".th-report-send").Click();
        dialog.WaitForAssertion(() => reported.IsCompleted.Should().BeTrue());
        (await reported).Should().BeTrue();
    }

    /// <summary>A second click while the first report is on its way sends nothing more.</summary>
    [Fact]
    public async Task WhileAReportIsOnItsWay_TheButtonWaits()
    {
        var pending = new TaskCompletionSource();
        _reports.Setup(client => client.ReportCommentAsync(It.IsAny<Guid>(), It.IsAny<ReportCommentHttpRequest>())).Returns(pending.Task);
        var (dialog, reported) = await OpenAsync();
        await SendAsync(dialog, "Insulting");

        dialog.WaitForAssertion(() => dialog.Find(".th-report-send").HasAttribute("disabled").Should().BeTrue());

        pending.SetResult();
        dialog.WaitForAssertion(() => reported.IsCompleted.Should().BeTrue());
    }

    private void Refusing(ApiException refusal)
        => _reports.Setup(client => client.ReportCommentAsync(It.IsAny<Guid>(), It.IsAny<ReportCommentHttpRequest>())).ThrowsAsync(refusal);

    // The wait for the dialog comes before anything is read in it, and the question is returned unanswered.
    private async Task<(IRenderedComponent<MudDialogProvider> Dialog, Task<bool> Reported)> OpenAsync()
    {
        var dialog = Render<MudDialogProvider>();
        var dialogs = Services.GetRequiredService<IDialogService>();
        Task<bool> reported = null!;
        await dialog.InvokeAsync(() =>
        {
            reported = ReportCommentDialogs.AskAsync(
                dialogs, "Report this comment", Comment, EventCallback.Factory.Create(this, () => { _readAgain++; }));
        });
        dialog.WaitForAssertion(() => dialog.FindAll(".th-report-send").Should().ContainSingle());

        return (dialog, reported);
    }

    private static async Task SendAsync(IRenderedComponent<MudDialogProvider> dialog, string ground)
    {
        await dialog.InvokeAsync(() => dialog.FindComponent<MudRadioGroup<string>>().Instance.ValueChanged.InvokeAsync(ground));
        dialog.WaitForAssertion(() => dialog.Find(".th-report-send").HasAttribute("disabled").Should().BeFalse());
        dialog.Find(".th-report-send").Click();
    }
}
