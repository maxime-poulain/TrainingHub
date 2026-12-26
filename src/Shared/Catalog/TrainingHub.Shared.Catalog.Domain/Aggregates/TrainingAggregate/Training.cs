using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.DomainEvents;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.Specifications;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;

namespace TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;

/// <summary>
/// A training a trainer publishes.
/// <para>
/// The aggregate root of its own boundary: its constructor is private, its topics are exposed
/// read-only, and every transition goes through a behavior method that either succeeds entirely
/// or changes nothing. It accepts value objects, never a raw <see langword="string"/> — turning
/// input into those is the application layer's job.
/// </para>
/// </summary>
public sealed class Training : AggregateRoot<TrainingId>
{
    /// <summary>
    /// How many trainings one trainer may publish: no trainer's catalog holds more than ten.
    /// </summary>
    /// <remarks>
    /// A business rule, not a technical bound — the number is the domain expert's, and it lives
    /// here because the rule is about trainings even though it is counted per trainer, exactly
    /// as title uniqueness is. <see cref="CreateAsync"/>, <see cref="PublishAsync"/> and the
    /// transfer enforce it, because each of them adds to what the trainer holds. A draft holds no
    /// place, so nothing limits how many a trainer keeps (ADR 0226).
    /// </remarks>
    public const int MaximumPerTrainer = 10;

    private readonly List<Topic> _topics = [];

    /// <summary>
    /// The topics this training is filed under. Read-only: a caller changes them through a
    /// behavior method or not at all.
    /// </summary>
    public IReadOnlyCollection<Topic> Topics => _topics.AsReadOnly();

    /// <summary>
    /// The training's title.
    /// </summary>
    public TrainingTitle Title { get; private set; } = null!;

    /// <summary>
    /// What a participant leaves with, or <see langword="null"/> while a draft does not say.
    /// </summary>
    public AcquiredSkills? AcquiredSkills { get; private set; }

    /// <summary>
    /// The training's description, or <see langword="null"/> while a draft has none.
    /// </summary>
    /// <remarks>
    /// Missing in a draft alone, or in the withheld training a draft became: a published training
    /// always has one, with its prerequisites, its acquired skills and at least one topic
    /// (ADR 0226).
    /// </remarks>
    public TrainingDescription? Description { get; private set; }

    /// <summary>
    /// What a participant needs beforehand, or <see langword="null"/> while a draft does not say.
    /// </summary>
    public TrainingPrerequisites? Prerequisites { get; private set; }

    /// <summary>
    /// What the training usually costs, as its trainer suggests it, or <see langword="null"/> when
    /// they suggest nothing.
    /// </summary>
    /// <remarks>
    /// Never what a participant pays: a seat is priced by its session (ADR 0124). A new session of
    /// this training starts from it and keeps its own afterwards, so changing it reprices nothing
    /// already planned (ADR 0125).
    /// </remarks>
    public IndicativePrice? IndicativePrice { get; private set; }

    /// <summary>
    /// The trainer that owns this training.
    /// </summary>
    public TrainerId TrainerId { get; private set; } = null!;

    /// <summary>
    /// Whether this training is a draft, published or withheld.
    /// </summary>
    /// <remarks>
    /// A training starts as a draft, and <see cref="CreateAsync"/> publishes the one its trainer
    /// offers at once. Every later move announces itself.
    /// <para>
    /// This is half of what makes a training publicly visible. The other half is its owner's
    /// standing, and the pair is composed at the point of asking rather than stored here — a
    /// suspension writes one field on one aggregate and touches no training at all (ADR 0050).
    /// </para>
    /// </remarks>
    public TrainingStatus Status { get; private set; } = TrainingStatus.Draft;

    /// <summary>
    /// The instant this training was published for the first time, or <see langword="null"/> while
    /// it never was.
    /// </summary>
    /// <remarks>
    /// Written once and never moved: a training taken back to a draft and published again is back,
    /// not new, so it keeps its place among the newest trainings of the public catalog (ADR 0226).
    /// </remarks>
    public DateTimeOffset? FirstPublishedOn { get; private set; }

    /// <summary>
    /// Why the administration withheld this training, or <see langword="null"/> when it did not.
    /// </summary>
    /// <remarks>
    /// The invariant is stated in both directions: the reason is present <em>if and only if</em>
    /// <see cref="Status"/> is <see cref="TrainingStatus.Withheld"/>. That is what forbids an orphan
    /// reason and a mute state alike, and it holds by construction — <see cref="Withhold"/> and
    /// <see cref="Release"/> are the only writers, and each moves both fields together (ADR 0052).
    /// <para>
    /// It lives here rather than only on the fact that announced it, because the owner has to be
    /// able to read it afterwards and the outbox is swept (ADR 0033).
    /// </para>
    /// </remarks>
    public WithholdingReason? WithholdingReason { get; private set; }

    /// <summary>
    /// Private constructor used by the factories and by EF Core constructor
    /// binding (parameter names match the <c>Id</c> and <c>TrainerId</c> properties).
    /// </summary>
    private Training(TrainingId id, TrainerId trainerId) : base(id)
    {
        TrainerId = trainerId;
    }

    // Usually factory methods are implemented in a separate Factory class.
    // a `TrainingFactory` class would be responsible for creating Training objects.
    // This is a simplified version of a factory method. Furthermore the logic to build
    // the object is not complex enough to justify a separate class.
    // Refactoring to a factory class would not be complicated though.
    // It might have been if we were using the constructor to build the object.
    // The method takes value objects rather than a parameter object of primitives:
    // the shape of what the application layer receives is none of the domain's
    // business, and every part is already valid by the time it gets here.

    /// <summary>
    /// Creates a training its trainer publishes at once.
    /// </summary>
    /// <remarks>
    /// It answers the same rules as <see cref="PublishAsync"/>, because it grows the public catalog
    /// as much: the quota has room and nothing a visitor reads is missing.
    /// </remarks>
    /// <param name="trainingId">The identifier of the training.</param>
    /// <param name="trainerId">The trainer who owns it.</param>
    /// <param name="title">Its title.</param>
    /// <param name="description">Its description, which a published training needs.</param>
    /// <param name="prerequisites">Its prerequisites, which a published training needs.</param>
    /// <param name="acquiredSkills">Its acquired skills, which a published training needs.</param>
    /// <param name="topics">Its topics, of which a published training needs at least one.</param>
    /// <param name="indicativePrice">The price its trainer suggests, if any.</param>
    /// <param name="now">The present instant, kept as the first publication.</param>
    /// <param name="titleChecker">Answers whether the trainer already uses the title.</param>
    /// <param name="trainingCounter">Answers how many trainings count toward the quota.</param>
    /// <param name="trainerStanding">Answers whether the trainer is under sanction.</param>
    /// <param name="trainerVerification">Answers whether the trainer's account is verified.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The published training, or the rules that refused it.</returns>
    public static async Task<Result<Training>> CreateAsync(
        TrainingId trainingId,
        TrainerId trainerId,
        TrainingTitle title,
        TrainingDescription? description,
        TrainingPrerequisites? prerequisites,
        AcquiredSkills? acquiredSkills,
        IReadOnlyCollection<Topic> topics,
        IndicativePrice? indicativePrice,
        DateTimeOffset now,
        IUniquenessTitleChecker titleChecker,
        ITrainingCounter trainingCounter,
        ITrainerStanding trainerStanding,
        ITrainerVerification trainerVerification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainerId);
        ArgumentNullException.ThrowIfNull(topics);
        ArgumentNullException.ThrowIfNull(trainingCounter);
        ArgumentNullException.ThrowIfNull(trainerStanding);
        ArgumentNullException.ThrowIfNull(trainerVerification);

        var admissionResult = await AdmitCreatorAsync(
            trainerId, trainerStanding, trainerVerification, cancellationToken);

        return await admissionResult.MatchAsync(
            async () =>
            {
                // Asked before the content is even looked at: no title makes an eleventh training
                // acceptable, so a full catalog refuses the creation whole rather than per field.
                var published = await trainingCounter.CountForTrainerAsync(trainerId, cancellationToken);
                if (published >= MaximumPerTrainer)
                {
                    return Result<Training>.Failure(TrainingErrorCodes.CatalogFull,
                        $"A trainer cannot publish more than {MaximumPerTrainer} trainings.");
                }

                var missing = MissingToBePublished(description, prerequisites, acquiredSkills, topics);
                if (missing.Any())
                {
                    return Result<Training>.Failure(missing);
                }

                var training = new Training(trainingId, trainerId);
                var applyResult = await training.ApplyEditionAsync(
                    title, description, prerequisites, acquiredSkills, topics, indicativePrice, titleChecker, cancellationToken);

                return applyResult.Match(
                    () =>
                    {
                        training.Status = TrainingStatus.Published;
                        training.FirstPublishedOn = now;
                        training.AddDomainEvent(new TrainingCreatedDomainEvent(training.Id, training.TrainerId));
                        return Result<Training>.Success(training);
                    },
                    Result<Training>.Failure);
            },
            Result<Training>.FailureAsync);
    }

    /// <summary>
    /// Creates a training its trainer keeps as a draft, finished or not.
    /// </summary>
    /// <remarks>
    /// The title is the one thing a draft needs: its trainer has to find it again among their
    /// trainings, and it is taken like any other title of theirs. Everything else may wait for the
    /// publication, which asks for it. No counter is taken, because a draft holds no place in the
    /// quota (ADR 0226). The trainer answers the same questions as for a published training: who is
    /// suspended or unverified creates nothing at all.
    /// </remarks>
    /// <param name="trainingId">The identifier of the training.</param>
    /// <param name="trainerId">The trainer who owns it.</param>
    /// <param name="title">Its title.</param>
    /// <param name="description">Its description, if it has one yet.</param>
    /// <param name="prerequisites">Its prerequisites, if it has any yet.</param>
    /// <param name="acquiredSkills">Its acquired skills, if it has any yet.</param>
    /// <param name="topics">Its topics, possibly none.</param>
    /// <param name="indicativePrice">The price its trainer suggests, if any.</param>
    /// <param name="titleChecker">Answers whether the trainer already uses the title.</param>
    /// <param name="trainerStanding">Answers whether the trainer is under sanction.</param>
    /// <param name="trainerVerification">Answers whether the trainer's account is verified.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The draft, or the rule that refused it.</returns>
    public static async Task<Result<Training>> CreateDraftAsync(
        TrainingId trainingId,
        TrainerId trainerId,
        TrainingTitle title,
        TrainingDescription? description,
        TrainingPrerequisites? prerequisites,
        AcquiredSkills? acquiredSkills,
        IReadOnlyCollection<Topic> topics,
        IndicativePrice? indicativePrice,
        IUniquenessTitleChecker titleChecker,
        ITrainerStanding trainerStanding,
        ITrainerVerification trainerVerification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainerId);
        ArgumentNullException.ThrowIfNull(trainerStanding);
        ArgumentNullException.ThrowIfNull(trainerVerification);

        var admissionResult = await AdmitCreatorAsync(
            trainerId, trainerStanding, trainerVerification, cancellationToken);

        return await admissionResult.MatchAsync(
            async () =>
            {
                var training = new Training(trainingId, trainerId);
                var applyResult = await training.ApplyEditionAsync(
                    title, description, prerequisites, acquiredSkills, topics, indicativePrice, titleChecker, cancellationToken);

                return applyResult.Match(
                    () =>
                    {
                        training.AddDomainEvent(new TrainingCreatedDomainEvent(training.Id, training.TrainerId));
                        return Result<Training>.Success(training);
                    },
                    Result<Training>.Failure);
            },
            Result<Training>.FailureAsync);
    }

    /// <summary>
    /// Whether this trainer may create a training at all, published or not.
    /// </summary>
    private static async Task<Result> AdmitCreatorAsync(
        TrainerId trainerId,
        ITrainerStanding trainerStanding,
        ITrainerVerification trainerVerification,
        CancellationToken cancellationToken)
    {
        // Standing first: the refusal of a sanction depends on nothing else (ADR 0050).
        if (await trainerStanding.IsSuspendedAsync(trainerId, cancellationToken))
        {
            return Result.Failure(TrainingErrorCodes.TrainerSuspended,
                "A suspended trainer cannot create a training.");
        }

        // An account that never proved its address owns no training, a draft included (ADR 0090).
        // Creation and transfer are the only doors to owning one, which is why publishing never
        // asks: an unverified trainer has nothing to publish.
        if (!await trainerVerification.IsVerifiedAsync(trainerId, cancellationToken))
        {
            return Result.Failure(TrainingErrorCodes.TrainerUnverified,
                "An unverified trainer cannot create a training.");
        }

        return Result.Success();
    }

    /// <summary>
    /// Names everything a training lacks to be on offer, all at once.
    /// </summary>
    /// <remarks>
    /// The title is not asked about, since no training exists without one, and neither is the
    /// price, which stays a suggestion (ADR 0125).
    /// </remarks>
    private static ErrorCollection MissingToBePublished(
        TrainingDescription? description,
        TrainingPrerequisites? prerequisites,
        AcquiredSkills? acquiredSkills,
        IReadOnlyCollection<Topic> topics)
    {
        var missing = new ErrorCollection();

        if (description is null)
        {
            missing.Add(new Error(TrainingErrorCodes.Incomplete, "A published training needs a description."));
        }

        if (prerequisites is null)
        {
            missing.Add(new Error(TrainingErrorCodes.Incomplete, "A published training needs prerequisites."));
        }

        if (acquiredSkills is null)
        {
            missing.Add(new Error(TrainingErrorCodes.Incomplete, "A published training needs acquired skills."));
        }

        if (topics.Count == 0)
        {
            missing.Add(new Error(TrainingErrorCodes.Incomplete, "A published training needs at least one topic."));
        }

        return missing;
    }

    /// <summary>
    /// Whether this training answers to the given trainer.
    /// </summary>
    /// <remarks>
    /// The rule itself lives in <see cref="Specifications.TrainingOwnedBySpecification"/>; this
    /// method is the aggregate wearing it, so a use case asks the object it holds rather than
    /// instantiating machinery. Kept a question on purpose — the decision of what refusing means
    /// (a 404 rather than a 403, here) belongs to the caller, not to the aggregate.
    /// </remarks>
    /// <param name="trainerId">The trainer asking.</param>
    /// <returns><see langword="true"/> when that trainer published this training.</returns>
    public bool IsOwnedBy(TrainerId trainerId)
    {
        ArgumentNullException.ThrowIfNull(trainerId);

        return new Specifications.TrainingOwnedBySpecification(trainerId).IsSatisfiedBy(this);
    }

    /// <summary>
    /// Offers this draft to the public, when its owner's standing, their catalog and its own
    /// content allow it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The capacity question is asked here, and that is the whole reason this method takes a
    /// counter. A draft holds no place in the quota, so publishing is the act that takes one.
    /// </para>
    /// <para>
    /// The first publication is the one that dates the training: a training published again keeps
    /// the instant it was first offered at (ADR 0226).
    /// </para>
    /// </remarks>
    /// <param name="now">The present instant, kept when this is the first publication.</param>
    /// <param name="trainerStanding">Answers whether the owner is under sanction.</param>
    /// <param name="trainingCounter">Answers how many trainings the owner already publishes.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>Success, or the rule that refused.</returns>
    public async Task<Result> PublishAsync(
        DateTimeOffset now,
        ITrainerStanding trainerStanding,
        ITrainingCounter trainingCounter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainerStanding);
        ArgumentNullException.ThrowIfNull(trainingCounter);

        // Asked first, like the transfer asks whether the recipient is already the owner: a move
        // to the state the aggregate is already in makes the rules below vacuous, and answering
        // it with success would put a fact on the wire that nothing happened for.
        if (Status == TrainingStatus.Published)
        {
            return Result.Failure(TrainingErrorCodes.AlreadyPublished,
                "This training is already published.");
        }

        // The refusal the third state exists to produce, and the reason setting Draft would have
        // been worth nothing: this endpoint is the owner's, so an administration that only took a
        // training back to a draft would be undone by one request (ADR 0052).
        if (TrainingIsWithheldSpecification.Instance.IsSatisfiedBy(this))
        {
            return Result.Failure(TrainingErrorCodes.Withheld,
                "This training has been withheld and its owner cannot publish it.");
        }

        if (await trainerStanding.IsSuspendedAsync(TrainerId, cancellationToken))
        {
            return Result.Failure(TrainingErrorCodes.TrainerSuspended,
                "A suspended trainer cannot publish a training.");
        }

        var published = await trainingCounter.CountForTrainerAsync(TrainerId, cancellationToken);
        if (published >= MaximumPerTrainer)
        {
            return Result.Failure(TrainingErrorCodes.CatalogFull,
                $"A trainer cannot publish more than {MaximumPerTrainer} trainings.");
        }

        var missing = MissingToBePublished(Description, Prerequisites, AcquiredSkills, _topics);
        if (missing.Any())
        {
            return Result.Failure(missing);
        }

        Status = TrainingStatus.Published;
        FirstPublishedOn ??= now;
        AddDomainEvent(new TrainingPublishedDomainEvent(Id, TrainerId));

        return Result.Success();
    }

    /// <summary>
    /// Unpublishes this training, which is a draft again.
    /// </summary>
    /// <remarks>
    /// Takes no port, and that is still a decision rather than an omission — but no longer the same
    /// one. Unpublishing shrinks what the public sees, so no rule about capacity can stand in its
    /// way; a suspended trainer may not unpublish either, and that refusal is the boundary's rather
    /// than this aggregate's (ADR 0053). The signature stays empty so the domain does not grow a
    /// rule it would answer for one caller twice. The training keeps its title and its content; what
    /// it gives up is its place in the quota and its entry in the search index.
    /// </remarks>
    /// <returns>Success, or a refusal when the training was already a draft.</returns>
    public Result Unpublish()
    {
        if (Status == TrainingStatus.Draft)
        {
            return Result.Failure(TrainingErrorCodes.AlreadyUnpublished,
                "This training is already a draft.");
        }

        // The owner cannot leave Withheld by any door, and this is the second one. Refusing only in
        // PublishAsync would leave the interdiction liftable in two moves — unpublish, then publish
        // — each of them through a check that passed, which is the shape of the bypass ADR 0050
        // found in the quota.
        if (TrainingIsWithheldSpecification.Instance.IsSatisfiedBy(this))
        {
            return Result.Failure(TrainingErrorCodes.Withheld,
                "This training has been withheld and its owner cannot change that.");
        }

        Status = TrainingStatus.Draft;
        AddDomainEvent(new TrainingUnpublishedDomainEvent(Id, TrainerId));

        return Result.Success();
    }

    /// <summary>
    /// Takes this training out of public view by administrative decision, with a reason its owner
    /// can read.
    /// </summary>
    /// <remarks>
    /// Accepts either starting state, and that is deliberate: prohibited content is prohibited
    /// whether or not it is currently on offer, and withholding a draft is precisely what stops its
    /// owner publishing it.
    /// <para>
    /// The training keeps its place in the quota. ADR 0050 made the ten count what the public can
    /// see, on the grounds that a trainer who unpublishes ten should not lose their catalog for
    /// ever — but that argument is about an owner choosing to unpublish, and freeing a slot by
    /// being moderated is a perverse incentive. See
    /// <see cref="Specifications.TrainingCountsTowardTheQuotaSpecification"/>.
    /// </para>
    /// <para>
    /// Who may call this is not the domain's business, exactly as <see cref="IsOwnedBy"/> answers a
    /// question and leaves the caller to decide what refusing means. The role lives at the API
    /// (ADR 0051).
    /// </para>
    /// </remarks>
    /// <param name="reason">Why the training is being withheld.</param>
    /// <returns>Success, or a refusal when the training was already withheld.</returns>
    public Result Withhold(WithholdingReason reason)
    {
        ArgumentNullException.ThrowIfNull(reason);

        if (TrainingIsWithheldSpecification.Instance.IsSatisfiedBy(this))
        {
            return Result.Failure(TrainingErrorCodes.AlreadyWithheld,
                "This training is already withheld.");
        }

        Status = TrainingStatus.Withheld;
        WithholdingReason = reason;
        AddDomainEvent(new TrainingWithheldDomainEvent(Id, TrainerId, Title, reason));

        return Result.Success();
    }

    /// <summary>
    /// Lifts the interdiction, leaving the training a draft.
    /// </summary>
    /// <remarks>
    /// It lands on <see cref="TrainingStatus.Draft"/> and never on
    /// <see cref="TrainingStatus.Published"/>, and no memory of the state before the withholding is
    /// kept. The administration lifts an interdiction; it does not decide to put a training back in
    /// the window. Restoring the prior state would need a second field, written on every
    /// withholding and read once — the kind of field ADR 0050 refused when the behavior can be had
    /// without it (ADR 0052).
    /// </remarks>
    /// <returns>Success, or a refusal when there was nothing to lift.</returns>
    public Result Release()
    {
        if (!TrainingIsWithheldSpecification.Instance.IsSatisfiedBy(this))
        {
            return Result.Failure(TrainingErrorCodes.NotWithheld,
                "This training is not withheld, so there is nothing to release.");
        }

        Status = TrainingStatus.Draft;
        WithholdingReason = null;
        AddDomainEvent(new TrainingReleasedDomainEvent(Id, TrainerId));

        return Result.Success();
    }

    /// <summary>
    /// Marks this training for deletion at its owner's request, announcing the fact so that what was
    /// built from it — its entry in the search index, first of all — can be dealt with.
    /// </summary>
    /// <remarks>
    /// Deleting a training used to raise nothing at all, which is why an indexed training outlived
    /// its own rows in the index for ever. The method mirrors <c>Trainer.MarkForDeletion</c>: the
    /// aggregate states the fact, and removing the rows stays the repository's act in the same unit
    /// of work.
    /// <para>
    /// Deletion survives <see cref="Unpublish"/> rather than being replaced by it, and answers a
    /// different need: the training created by mistake. Only a draft is deleted this way (ADR 0151):
    /// a published training is taken back to a draft first, so nothing a visitor reads
    /// is one call from gone, and a withheld one is not its owner's to remove, since deleting it
    /// would lift the interdiction and free the place in the quota it keeps (ADR 0052). Erasing an
    /// account removes every training whatever its state, through <see cref="EraseWithItsTrainer"/>.
    /// </para>
    /// </remarks>
    /// <returns>Success, or a refusal when the training is still published or is withheld.</returns>
    public Result MarkForDeletion()
    {
        if (Status == TrainingStatus.Published)
        {
            return Result.Failure(TrainingErrorCodes.StillPublished,
                "Take this training back to a draft before deleting it.");
        }

        if (TrainingIsWithheldSpecification.Instance.IsSatisfiedBy(this))
        {
            return Result.Failure(TrainingErrorCodes.Withheld,
                "This training has been withheld and its owner cannot delete it.");
        }

        AddDomainEvent(new TrainingDeletedDomainEvent(Id, TrainerId));

        return Result.Success();
    }

    /// <summary>
    /// Marks this training for deletion with the trainer who owns it, whatever its state, announcing
    /// the fact as an owner's deletion does.
    /// </summary>
    /// <remarks>
    /// The one door that removes a published or a withheld training (ADR 0151): an erased account
    /// takes all of its data with it (ADR 0085), and a sanction outlives no trainer. Reached through
    /// the reaction to the trainer's deletion alone, which a rule holds.
    /// </remarks>
    /// <returns>Success: nothing refuses the erasure of a training with its trainer.</returns>
    public Result EraseWithItsTrainer()
    {
        AddDomainEvent(new TrainingDeletedDomainEvent(Id, TrainerId));

        return Result.Success();
    }

    /// <summary>
    /// Hands this training to a new owner: raises the fact — both owners on it — then reassigns.
    /// </summary>
    /// <remarks>
    /// Internal on purpose (ADR 0036): the only public path to reassignment is
    /// <see cref="TrainingTransferDomainService"/>, whose signature demands the recipient-side facts,
    /// so a transfer that skipped the capacity and title questions does not compile outside the
    /// domain assembly — the same compile-time answer creation gives through its factory.
    /// <para>
    /// Nothing refuses it today: every rule of a transfer is asked by the service before it gets
    /// here.
    /// </para>
    /// </remarks>
    /// <param name="newOwner">The trainer receiving the training.</param>
    /// <returns>Success: nothing refuses the reassignment today.</returns>
    internal Result TransferTo(TrainerId newOwner)
    {
        ArgumentNullException.ThrowIfNull(newOwner);

        // Raised before the assignment: the event needs the former owner, and the aggregate is
        // about to forget them.
        AddDomainEvent(new TrainingTransferredDomainEvent(Id, TrainerId, newOwner));
        TrainerId = newOwner;

        return Result.Success();
    }

    /// <summary>
    /// Replaces the content of this training, whose status does not move.
    /// </summary>
    /// <remarks>
    /// A published training is edited whole or not at all: visitors are reading it, so it cannot
    /// lose what it needed to be published (ADR 0226). A draft, or a training the administration
    /// withholds, may be left unfinished.
    /// </remarks>
    /// <param name="title">The new title.</param>
    /// <param name="description">The new description, or <see langword="null"/> for none.</param>
    /// <param name="prerequisites">The new prerequisites, or <see langword="null"/> for none.</param>
    /// <param name="acquiredSkills">The new acquired skills, or <see langword="null"/> for none.</param>
    /// <param name="topics">The complete set of topics after the edit, possibly empty.</param>
    /// <param name="indicativePrice">The new suggested price, or <see langword="null"/> for none.</param>
    /// <param name="titleChecker">Answers whether the owner already uses the title.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>Success, or everything that refused the edit.</returns>
    public async Task<Result> EditAsync(
        TrainingTitle title,
        TrainingDescription? description,
        TrainingPrerequisites? prerequisites,
        AcquiredSkills? acquiredSkills,
        IReadOnlyCollection<Topic> topics,
        IndicativePrice? indicativePrice,
        IUniquenessTitleChecker titleChecker,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(topics);

        if (Status == TrainingStatus.Published)
        {
            var missing = MissingToBePublished(description, prerequisites, acquiredSkills, topics);
            if (missing.Any())
            {
                return Result.Failure(missing);
            }
        }

        var result = await ApplyEditionAsync(
            title, description, prerequisites, acquiredSkills, topics, indicativePrice, titleChecker, cancellationToken);

        return result.Tap(() => AddDomainEvent(new TrainingEditedDomainEvent(Id, TrainerId)));
    }

    /// <summary>
    /// Applies the given content and, only when the title is available, mutates the
    /// aggregate. Raises no domain event: the callers each raise the event matching
    /// their intent (created vs edited).
    /// </summary>
    /// <remarks>
    /// Every argument is a value object, so nothing here can be malformed. The one
    /// rule left to enforce is the only one the aggregate cannot decide on its own:
    /// a title must be unique among the trainings of the same trainer.
    /// </remarks>
    private async Task<Result> ApplyEditionAsync(
        TrainingTitle title,
        TrainingDescription? description,
        TrainingPrerequisites? prerequisites,
        AcquiredSkills? acquiredSkills,
        IReadOnlyCollection<Topic> topics,
        IndicativePrice? indicativePrice,
        IUniquenessTitleChecker titleChecker,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(topics);
        ArgumentNullException.ThrowIfNull(titleChecker);

        if (title != Title)
        {
            var titleExists = await titleChecker.TitleForTrainerExistsAsync(title, TrainerId, cancellationToken);
            if (titleExists)
            {
                return Result.Failure(TrainingErrorCodes.DuplicateTitle,
                    "A training with the same title already exists for this trainer.");
            }
        }

        Title = title;
        Description = description;
        Prerequisites = prerequisites;
        AcquiredSkills = acquiredSkills;
        IndicativePrice = indicativePrice;

        _topics.Clear();
        _topics.AddRange(topics.Distinct());

        return Result.Success();
    }
}
