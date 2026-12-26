using TrainingHub.DDD.Catalog.Application.Services.TrainingServices;
using TrainingHub.Shared;
using TrainingHub.Shared.Catalog.Application.Queries;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using Moq;

namespace TrainingHub.DDD.Catalog.Application.Tests.Helpers;

/// <summary>
/// Training service test fixture.
/// </summary>
public sealed class TrainingServiceTestFixture
{
    /// <summary>The transaction held across the count and save.</summary>
    public Mock<ICatalogQuotaLock> Quota { get; } = new();

    /// <summary>Allow a successful write to commit its quota transaction.</summary>
    public TrainingServiceTestFixture()
    {
        TrainingRepository
            .Setup(repository => repository.LockQuotaAsync(It.IsAny<TrainerId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Quota.Object);
        Clock.Setup(clock => clock.GetUtcNow()).Returns(Now);
    }

    /// <summary>The instant every use case reads, so that a first publication can be recognized.</summary>
    public static DateTimeOffset Now { get; } = new(2026, 6, 1, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The clock answering <see cref="Now"/>.</summary>
    public Mock<TimeProvider> Clock { get; } = new();

    /// <summary>
    /// Trainer repository.
    /// </summary>
    public Mock<ITrainerRepository> TrainerRepository { get; } = new();

    /// <summary>
    /// Title checker.
    /// </summary>
    public Mock<IUniquenessTitleChecker> TitleChecker { get; } = new();

    /// <summary>
    /// Training counter. Answers zero unless a test raises it: an empty catalog is the
    /// default, so only the tests about the capacity rule mention it.
    /// </summary>
    public Mock<ITrainingCounter> TrainingCounter { get; } = new();

    /// <summary>
    /// Training repository.
    /// </summary>
    public Mock<ITrainingRepository> TrainingRepository { get; } = new();

    /// <summary>
    /// Trainer standing — answers "not suspended" unless a test says otherwise (ADR 0050).
    /// </summary>
    public Mock<ITrainerStanding> TrainerStanding { get; } = new();

    /// <summary>
    /// Trainer verification — answers "verified" unless a test says otherwise, because a bare
    /// mock would answer <see langword="false"/> and fail every fact that is not about the
    /// rule (ADR 0090).
    /// </summary>
    public Mock<ITrainerVerification> TrainerVerification { get; } = Verified();

    /// <summary>
    /// Current user service.
    /// </summary>
    public Mock<ICurrentUserService> CurrentUserService { get; } = new();

    /// <summary>
    /// Unit of work.
    /// </summary>
    public Mock<IUnitOfWork> UnitOfWork { get; } = new();

    /// <summary>
    /// The names of a page's owners. Answers an empty map unless a test says otherwise, which is
    /// what a row with an owner nobody answers to looks like.
    /// </summary>
    public Mock<ITrainerNamesQuery> TrainerNames { get; } = Named([]);

    /// <summary>
    /// A names query answering exactly the map it is given.
    /// </summary>
    /// <remarks>
    /// Empty by default rather than left to Moq, which would answer a task carrying
    /// <see langword="null"/> and turn "this trainer has no name on file" — a state the row is
    /// designed for — into a reference exception three frames away.
    /// </remarks>
    /// <param name="names">The names to answer.</param>
    public static Mock<ITrainerNamesQuery> Named(Dictionary<Guid, string> names)
    {
        var query = new Mock<ITrainerNamesQuery>();

        query
            .Setup(names => names.GetAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(names);

        return query;
    }

    /// <summary>
    /// A verification port answering yes, the state every fact but the rule's own starts from.
    /// </summary>
    public static Mock<ITrainerVerification> Verified()
    {
        var verification = new Mock<ITrainerVerification>();

        verification
            .Setup(port => port.IsVerifiedAsync(It.IsAny<TrainerId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        return verification;
    }

    /// <summary>
    /// Create sut.
    /// </summary>
    public TrainingApplicationService CreateSut() => new(
        TrainerRepository.Object,
        TrainerNames.Object,
        TitleChecker.Object,
        TrainingCounter.Object,
        TrainerStanding.Object,
        TrainerVerification.Object,
        TrainingRepository.Object,
        CurrentUserService.Object,
        Clock.Object,
        UnitOfWork.Object);
}
