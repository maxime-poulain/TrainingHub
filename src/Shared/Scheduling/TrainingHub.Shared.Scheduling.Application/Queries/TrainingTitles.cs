using TrainingHub.Shared.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// The title of one training, asked of the Catalog for a notice that names it.
/// </summary>
public static class TrainingTitles
{
    /// <summary>
    /// The title of the training, or <see langword="null"/> when the Catalog no longer holds it, as
    /// after a deletion: a notice then says "a session" rather than fail on a title it cannot have.
    /// </summary>
    /// <param name="titleQuery">The Catalog's answer, through the port no context owns (ADR 0116).</param>
    /// <param name="trainingId">The training.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public static async Task<string?> TitleOfAsync(
        this ITrainingTitleQuery titleQuery,
        Guid trainingId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(titleQuery);

        var titles = await titleQuery.FindTitlesAsync([trainingId], cancellationToken);

        return titles.GetValueOrDefault(trainingId);
    }
}
