using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Translations;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Infrastructure;

/// <summary>
/// What a session change tells the trainer, for every way it can end (ADR 0010).
/// </summary>
public sealed class SessionChangesTests : ComponentTest
{
    /// <summary>An accepted change says so, and answers that it was accepted.</summary>
    [Fact]
    public async Task AnAcceptedChange_SaysSo()
    {
        var accepted = await TryAsync(() => Task.CompletedTask);

        accepted.Should().BeTrue();
        Shown().Should().ContainSingle().Which.Message.Should().Be("Saved.");
    }

    /// <summary>
    /// A change another request beat is told as such, a missing session as missing, a refusal in
    /// the session's own words, and anything else as a failure to retry.
    /// </summary>
    [Theory]
    [InlineData(412, "This session changed meanwhile. It has been reloaded: check it, then try again.")]
    [InlineData(404, "This session does not exist, or is not yours.")]
    [InlineData(400, "A session needs a price to be published.")]
    [InlineData(409, "A session needs a price to be published.")]
    public async Task ARefusedChange_IsToldWhy(int status, string told)
    {
        var accepted = await TryAsync(() => throw ApiExceptions.RefusedWithDomainErrors(status, "A session needs a price to be published."));

        accepted.Should().BeFalse();
        Shown().Should().ContainSingle().Which.Message.Should().Be(told);
    }

    /// <summary>A change that never reached the API asks the trainer to retry.</summary>
    [Fact]
    public async Task AChangeThatNeverArrived_AsksToRetry()
    {
        var accepted = await TryAsync(() => throw new HttpRequestException("down"));

        accepted.Should().BeFalse();
        Shown().Should().ContainSingle().Which.Message.Should().Be("The change could not be sent. Try again in a moment.");
    }

    private Task<bool> TryAsync(Func<Task> change) =>
        SessionChanges.TryAsync(
            change,
            Services.GetRequiredService<ISnackbar>(),
            Services.GetRequiredService<IStringLocalizer<SessionResources>>(),
            "Saved.");
}
