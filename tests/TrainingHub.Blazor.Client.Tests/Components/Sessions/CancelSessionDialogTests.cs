using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>
/// The dialog that cancels a published session: a cause among the trainer's own, a note that stays
/// with them, and a dismissing button that keeps the session. Opened through its helper and a
/// rendered <see cref="MudDialogProvider"/>, the way the session page opens it.
/// </summary>
public sealed class CancelSessionDialogTests : ComponentTest
{
    /// <summary>
    /// The cause is required, and only the four a trainer may give are offered; the choice carries
    /// the cause and the trimmed note.
    /// </summary>
    [Fact]
    public async Task OnlyTheTrainersCausesAreOffered_AndTheChoiceCarriesTheCauseAndNote()
    {
        var (provider, asking) = await OpenAsync();
        provider.Find(".th-cancel-confirm").HasAttribute("disabled").Should().BeTrue();
        provider.FindComponents<MudSelectItem<string>>().Select(item => item.Instance.Value)
            .Should().Equal("TrainerUnavailable", "VenueUnavailable", "InsufficientDemand", "Other");

        await provider.InvokeAsync(() => provider.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("VenueUnavailable"));
        await provider.InvokeAsync(() => provider.FindComponent<MudTextField<string>>().Instance.ValueChanged.InvokeAsync(" The hall was double-booked. "));
        provider.Find(".th-cancel-confirm").Click();

        provider.WaitForAssertion(() => asking.IsCompleted.Should().BeTrue());
        (await asking).Should().Be(new SessionCancellationChoice("VenueUnavailable", "The hall was double-booked."));
    }

    /// <summary>A cause with nothing written sends no note at all.</summary>
    [Fact]
    public async Task ACauseWithNothingWritten_SendsNoNote()
    {
        var (provider, asking) = await OpenAsync();

        await provider.InvokeAsync(() => provider.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("Other"));
        provider.Find(".th-cancel-confirm").Click();

        provider.WaitForAssertion(() => asking.IsCompleted.Should().BeTrue());
        (await asking).Should().Be(new SessionCancellationChoice("Other", null));
    }

    /// <summary>Keeping the session answers nothing, so the page cancels nothing.</summary>
    [Fact]
    public async Task KeepingTheSession_AnswersNothing()
    {
        var (provider, asking) = await OpenAsync();

        provider.Find(".th-cancel-keep").Click();

        provider.WaitForAssertion(() => asking.IsCompleted.Should().BeTrue());
        (await asking).Should().BeNull();
    }

    private async Task<(IRenderedComponent<MudDialogProvider> Provider, Task<SessionCancellationChoice?> Asking)> OpenAsync()
    {
        var provider = Render<MudDialogProvider>();
        var dialogService = Services.GetRequiredService<IDialogService>();
        Task<SessionCancellationChoice?> asking = null!;

        await provider.InvokeAsync(() => { asking = CancelSessionDialogs.AskAsync(dialogService, "Cancel this session?"); });
        provider.WaitForAssertion(() => provider.FindAll(".th-cancel-confirm").Should().ContainSingle());

        return (provider, asking);
    }
}
