using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>
/// The dialog that reschedules a day somebody enrolled for: it starts from the day's own hours,
/// asks why the day moves, and answers what the trainer chose. Opened through its helper and a
/// rendered <see cref="MudDialogProvider"/>, the way the planning tab opens it.
/// </summary>
public sealed class RescheduleDialogTests : ComponentTest
{
    private static readonly OccurrenceChoice Current = new(new DateTime(2027, 3, 15), new TimeSpan(9, 0, 0), new TimeSpan(12, 0, 0));

    /// <summary>
    /// The reason has no default, so the move cannot be sent before the trainer says whether notice
    /// was owed; once said, the choice carries it with the trimmed note.
    /// </summary>
    [Fact]
    public async Task TheReasonIsAsked_ThenTheChoiceCarriesItWithTheTrimmedNote()
    {
        var (provider, asking) = await OpenAsync();
        provider.Find(".th-reschedule-confirm").HasAttribute("disabled").Should().BeTrue();

        provider.Find(".th-reschedule-unforeseen input").Click();
        await provider.InvokeAsync(() => provider.FindComponents<MudTextField<string>>()
            .Single(field => field.Instance.Class == "th-reschedule-note").Instance.ValueChanged.InvokeAsync("  The venue flooded.  "));
        provider.Find(".th-reschedule-confirm").Click();

        provider.WaitForAssertion(() => asking.IsCompleted.Should().BeTrue());
        (await asking).Should().Be(new RescheduleChoice(Current.Day, Current.StartsAt, Current.EndsAt, "Unforeseen", "The venue flooded."));
    }

    /// <summary>A planned move with nothing written sends no note at all, rather than an empty one.</summary>
    [Fact]
    public async Task APlannedMoveWithNothingWritten_SendsNoNote()
    {
        var (provider, asking) = await OpenAsync();

        provider.Find(".th-reschedule-planned input").Click();
        provider.Find(".th-reschedule-confirm").Click();

        provider.WaitForAssertion(() => asking.IsCompleted.Should().BeTrue());
        (await asking)!.Note.Should().BeNull();
    }

    /// <summary>Backing out answers nothing, so the page sends nothing.</summary>
    [Fact]
    public async Task BackingOut_AnswersNothing()
    {
        var (provider, asking) = await OpenAsync();

        provider.FindAll("button").Single(button => button.TextContent.Trim() == "Cancel").Click();

        provider.WaitForAssertion(() => asking.IsCompleted.Should().BeTrue());
        (await asking).Should().BeNull();
    }

    private async Task<(IRenderedComponent<MudDialogProvider> Provider, Task<RescheduleChoice?> Asking)> OpenAsync()
    {
        var provider = Render<MudDialogProvider>();
        var dialogService = Services.GetRequiredService<IDialogService>();
        Task<RescheduleChoice?> asking = null!;

        await provider.InvokeAsync(() => { asking = RescheduleDialogs.AskAsync(dialogService, "Reschedule this occurrence", Current); });
        provider.WaitForAssertion(() => provider.FindAll(".th-reschedule-confirm").Should().ContainSingle());

        return (provider, asking);
    }
}
