using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Factories;

/// <summary>
/// The prerequisites the Catalog states for a session's training, judged by this context's own rule,
/// once for the member who reads them and for the seat they then ask for (ADR 0203).
/// </summary>
/// <remarks>
/// A training the Catalog no longer holds states nothing, and neither does one that went back to a
/// draft without prerequisites (ADR 0226), so nothing is asked and nothing is declared. A text this
/// context refuses would be skipped the same way, and an architecture rule holds the two contexts
/// to one bound so that none is.
/// </remarks>
public static class StatedPrerequisitesFactory
{
    /// <summary>
    /// Asks the Catalog what the training requires and turns the answer into the text to confirm.
    /// </summary>
    /// <param name="prerequisitesQuery">The Catalog's answer to what a training requires.</param>
    /// <param name="trainingId">The training the session delivers.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The text to confirm, or <see langword="null"/> when there is none.</returns>
    public static async Task<StatedPrerequisites?> FromTheTrainingAsync(
        ITrainingPrerequisitesQuery prerequisitesQuery,
        Guid trainingId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prerequisitesQuery);

        var stated = await prerequisitesQuery.FindPrerequisitesAsync(trainingId, cancellationToken);
        if (stated is null)
        {
            return null;
        }

        StatedPrerequisites? prerequisites = null;
        StatedPrerequisites.Create(stated).Switch(text => prerequisites = text, _ => { });

        return prerequisites;
    }
}
