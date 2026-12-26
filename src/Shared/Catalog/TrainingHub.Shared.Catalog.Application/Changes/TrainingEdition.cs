using TrainingHub.Shared.Catalog.Application.Factories;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Catalog.Application.Changes;

/// <summary>
/// Saves the content of a training and, when its trainer asks for it, moves it between a draft and
/// a published training in the same operation, once for both stacks (ADR 0226).
/// </summary>
/// <remarks>
/// Each rule stays the aggregate's: what a published training needs, the quota, the sanction. What
/// is decided here is the order in which the aggregate is asked, and it follows from those rules. A
/// training leaves the catalog before it is edited, because a published one refuses to lose its
/// content. A draft is edited before it is published, because what counts is the content the trainer
/// is publishing.
/// <para>
/// A refusal at any step fails the whole operation. Each stack saves only on success, so a trainer
/// never finds half of what they asked for.
/// </para>
/// </remarks>
public static class TrainingEdition
{
    /// <summary>
    /// Whether an edition that asks for this status publishes the training, which takes a place in
    /// its owner's quota and needs their lock (ADR 0163).
    /// </summary>
    /// <param name="training">The training as it was read.</param>
    /// <param name="status">The status asked for, or <see langword="null"/> to keep the present one.</param>
    /// <returns><see langword="true"/> when the training would enter the public catalog.</returns>
    public static bool Publishes(Training training, TrainingStatus? status)
    {
        ArgumentNullException.ThrowIfNull(training);

        return status == TrainingStatus.Published && training.Status != TrainingStatus.Published;
    }

    /// <summary>
    /// Stops a caller that names a status no trainer chooses, which is a defect and not a refusal.
    /// </summary>
    /// <remarks>
    /// A trainer saves a draft or publishes. <c>Withheld</c> is the administration's (ADR 0052), and
    /// every boundary refuses it by name before a use case runs. Going on with it would publish the
    /// training, or save it and drop the status without a word.
    /// </remarks>
    /// <param name="status">The status asked for, or <see langword="null"/> when none is named.</param>
    /// <exception cref="ArgumentOutOfRangeException">The status is not the trainer's to choose.</exception>
    public static void ThrowUnlessATrainerMayChoose(TrainingStatus? status)
    {
        if (status == TrainingStatus.Withheld)
        {
            throw new ArgumentOutOfRangeException(
                nameof(status), status, "A trainer saves a training as a draft or publishes it.");
        }
    }

    /// <summary>
    /// Edits the training and moves it to the status asked for.
    /// </summary>
    /// <param name="training">The training to edit.</param>
    /// <param name="details">Its new content.</param>
    /// <param name="status">The status asked for, or <see langword="null"/> to keep the present one.</param>
    /// <param name="now">The present instant, for a first publication.</param>
    /// <param name="titleChecker">Answers whether the owner already uses the title.</param>
    /// <param name="trainerStanding">Answers whether the owner is under sanction.</param>
    /// <param name="trainingCounter">Answers how many trainings count toward the quota.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>
    /// Success, or whatever refused the edit or the move. The training is then not to be saved: an
    /// earlier step may already have changed it.
    /// </returns>
    public static async Task<Result> ApplyAsync(
        Training training,
        TrainingDetails details,
        TrainingStatus? status,
        DateTimeOffset now,
        IUniquenessTitleChecker titleChecker,
        ITrainerStanding trainerStanding,
        ITrainingCounter trainingCounter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(training);
        ArgumentNullException.ThrowIfNull(details);
        ThrowUnlessATrainerMayChoose(status);

        var publishes = Publishes(training, status);

        var draftResult = status == TrainingStatus.Draft && training.Status != TrainingStatus.Draft
            ? training.Unpublish()
            : Result.Success();

        var editionResult = await draftResult.MatchAsync(
            async () => await training.EditAsync(
                details.Title,
                details.Description,
                details.Prerequisites,
                details.AcquiredSkills,
                details.Topics,
                details.IndicativePrice,
                titleChecker,
                cancellationToken),
            Result.FailureAsync);

        return await editionResult.MatchAsync(
            async () => publishes
                ? await training.PublishAsync(now, trainerStanding, trainingCounter, cancellationToken)
                : Result.Success(),
            Result.FailureAsync);
    }
}
