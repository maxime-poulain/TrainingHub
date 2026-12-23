using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// The places in a room held for the signed-in member by a make-up proposal, until they answer it (ADR 0211).
/// </summary>
/// <remarks>
/// The public offer counts such a place as taken, for everybody. Only the member's own enrollments tell them
/// that it is theirs, and only an enrollment read in full carries its make-ups. A held place is always in
/// another session of the training missed, so no other enrollment is read.
/// </remarks>
internal static class HeldPlaces
{
    // The most the API returns at once: nearly every member fits on one page.
    private const int PageSize = 100;

    /// <summary>Finds the sessions of a training that hold a place in their room for the caller.</summary>
    /// <returns>The proposal that holds it, for each session.</returns>
    internal static async Task<IReadOnlyDictionary<Guid, MakeUpHttpResponse>> ReadAsync(IEnrollmentClient client, Guid trainingId)
    {
        List<Guid> candidates = [];
        PagedHttpResponseOfEnrollmentHttpResponse page;
        var index = 0;
        do
        {
            page = await client.GetMineAsync(++index, PageSize);
            candidates.AddRange(page.Items
                .Where(enrollment => enrollment.Session?.TrainingId == trainingId
                                     && MakeUps.MayHaveMissedAClass(enrollment, DateTimeOffset.UtcNow))
                .Select(enrollment => enrollment.Id));
        }
        while (index < page.TotalPages);

        var enrollments = await Task.WhenAll(candidates.Select(client.GetEnrollmentByIdAsync));

        return enrollments
            .SelectMany(enrollment => enrollment.MakeUps ?? [])
            .Where(makeUp => makeUp is { Status: MakeUps.Proposed, Seat: MakeUps.Onsite, Class: not null, ConfirmBy: not null })
            .GroupBy(makeUp => makeUp.Class!.TrainingSessionId)
            .ToDictionary(held => held.Key, held => held.MaxBy(makeUp => makeUp.ConfirmBy)!);
    }
}
