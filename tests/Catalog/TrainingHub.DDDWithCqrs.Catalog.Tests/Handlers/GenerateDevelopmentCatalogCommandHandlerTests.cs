using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Development.GenerateCatalog;
using TrainingHub.Shared;
using TrainingHub.Shared.Catalog.Application.Development;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using Moq;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Tests.Handlers;

/// <summary>
/// Behavior covered for <c>GenerateDevelopmentCatalogCommandHandler</c> (ADR 0219).
/// </summary>
public sealed class GenerateDevelopmentCatalogCommandHandlerTests
{
    private readonly Mock<IGeneratedTrainerSource> _source = new();
    private readonly Mock<IDevelopmentAccounts> _accounts = new();
    private readonly Mock<ITrainerRepository> _trainerRepository = new();
    private readonly Mock<ITrainingRepository> _trainingRepository = new();
    private readonly Mock<IUniquenessTitleChecker> _titleChecker = new();
    private readonly Mock<ITrainingCounter> _trainingCounter = new();
    private readonly Mock<ITrainerStanding> _trainerStanding = new();
    private readonly Mock<ITrainerVerification> _trainerVerification = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private GenerateDevelopmentCatalogCommandHandler CreateSut()
    {
        _accounts
            .Setup(accounts => accounts.OpenAsync(It.IsAny<GeneratedTrainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Guid.NewGuid);
        _trainerVerification
            .Setup(verification => verification.IsVerifiedAsync(It.IsAny<TrainerId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        return new(
            _source.Object,
            _accounts.Object,
            _trainerRepository.Object,
            _trainingRepository.Object,
            _titleChecker.Object,
            _trainingCounter.Object,
            _trainerStanding.Object,
            _trainerVerification.Object,
            _unitOfWork.Object);
    }

    private void Draws(params GeneratedTrainer[] drawn) =>
        _source.Setup(source => source.Draw(drawn.Length)).Returns(drawn);

    private static GeneratedTrainer Trainer(params string[] titles) =>
        new(
            "trainer.one",
            "trainer.one@traininghub.local",
            "Ada",
            "Lovelace",
            "Teaches software design from worked examples.",
            [.. titles.Select(title => new GeneratedTraining(
                title,
                "A course about modeling a business in code, with exercises on real cases.",
                "Some experience of an object-oriented language.",
                "Participants can model an aggregate and defend its boundary.",
                ["Software Architecture"]))]);

    /// <summary>
    /// Generate, every trainer accepted, adds them all with their trainings.
    /// </summary>
    [Fact]
    public async Task Generate_EveryTrainerAccepted_AddsThemWithTheirTrainings()
    {
        Draws(Trainer("Aggregates in practice", "Domain events in practice"), Trainer("Value objects in practice"));
        var sut = CreateSut();

        var result = await sut.Handle(new GenerateDevelopmentCatalogCommand { Trainers = 2 }, CancellationToken.None);

        result.ShouldBeSuccess();
        _trainerRepository.Verify(repository => repository.Add(It.IsAny<Trainer>()), Times.Exactly(2));
        _trainingRepository.Verify(repository => repository.Add(It.IsAny<Training>()), Times.Exactly(3));
    }

    /// <summary>
    /// Generate, a refused training, stops there and saves nothing more of its trainer.
    /// </summary>
    [Fact]
    public async Task Generate_ARefusedTraining_StopsBeforeTheNextTrainer()
    {
        Draws(Trainer(""), Trainer("Value objects in practice"));
        var sut = CreateSut();

        var result = await sut.Handle(new GenerateDevelopmentCatalogCommand { Trainers = 2 }, CancellationToken.None);

        result.ShouldBeFailure();
        _accounts.Verify(
            accounts => accounts.OpenAsync(It.IsAny<GeneratedTrainer>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _trainingRepository.Verify(repository => repository.Add(It.IsAny<Training>()), Times.Never);
        _unitOfWork.Verify(unitOfWork => unitOfWork.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
