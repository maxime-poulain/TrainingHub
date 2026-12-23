using System.Net;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>Waits for the catalog to show or withdraw a trainer's public page.</summary>
/// <remarks>
/// The page follows the search index, which learns of a change through the outbox (ADR 0070), so every
/// fact that depends on it polls.
/// </remarks>
internal static class PublicPages
{
    /// <summary>Polls the profile until it answers the status expected, or gives up and answers.</summary>
    internal static async Task<HttpStatusCode> WaitForProfileStatusAsync(
        HttpClient anonymous,
        Guid trainerId,
        HttpStatusCode expected)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        var last = HttpStatusCode.Unused;

        while (DateTime.UtcNow < deadline)
        {
            last = (await anonymous.GetAsync($"/Catalog/trainers/{trainerId}")).StatusCode;

            if (last == expected)
            {
                return last;
            }

            await Task.Delay(100);
        }

        return last;
    }
}
