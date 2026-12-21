using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Factories;

/// <summary>
/// The title a new enrollment keeps: the one the Catalog states for the session's training when the
/// seat is taken, judged by this context's own rule, once for both stacks (ADR 0185).
/// </summary>
/// <remarks>
/// The Catalog's answer is plain text, and this context decides whether it makes an
/// <see cref="AgreedTitle"/>. It always does while the two contexts agree on how long a title may
/// be. A training the Catalog no longer holds, or a title this context would refuse, is no title to
/// keep rather than an enrollment that cannot be taken: the member asked for a seat, and their
/// history then names the training as the Catalog does when it is read.
/// </remarks>
public static class AgreedTitleFactory
{
    /// <summary>
    /// Asks the Catalog what the training is called and turns the answer into the title to keep.
    /// </summary>
    /// <param name="titleQuery">The Catalog's answer to what a training is called.</param>
    /// <param name="trainingId">The training the session delivers.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The title to keep, or <see langword="null"/> when there is none to take.</returns>
    public static async Task<AgreedTitle?> FromTheTrainingAsync(
        ITrainingTitleQuery titleQuery,
        Guid trainingId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(titleQuery);

        var stated = await titleQuery.TitleOfAsync(trainingId, cancellationToken);
        if (stated is null)
        {
            return null;
        }

        AgreedTitle? agreedTitle = null;
        AgreedTitle.Create(stated).Switch(title => agreedTitle = title, _ => { });

        return agreedTitle;
    }
}
