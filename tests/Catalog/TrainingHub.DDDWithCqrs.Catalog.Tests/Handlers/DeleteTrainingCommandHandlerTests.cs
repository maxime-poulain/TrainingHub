using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Delete;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.DomainEvents;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using Moq;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Tests.Handlers;

/// <summary>
/// Behavior covered for <c>DeleteTrainingCommandHandler</c>.
/// </summary>
public sealed class DeleteTrainingCommandHandlerTests
{
    private readonly Mock<ITrainingRepository> _trainingRepository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private DeleteTrainingCommandHandler CreateSut() =>
        new(_trainingRepository.Object, _unitOfWork.Object);

    /// <summary>
    /// Handle, existing training, returns success.
    /// </summary>
    [Fact]
    public async Task Handle_ExistingTraining_ReturnsSuccess()
    {
        var training = await new TrainingBuilder().BuildWithdrawnAsync();
        _trainingRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<TrainingId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(training);
        var sut = CreateSut();

        var result = await sut.Handle(new DeleteTrainingCommand(training.Id.Value), CancellationToken.None);

        result.ShouldBeSuccess();
        _trainingRepository.Verify(r => r.Delete(training), Times.Once);
        _unitOfWork.Verify(
            uow => uow.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// Handle, a withheld training, is refused, and nothing is staged nor saved: deleting it would
    /// lift the interdiction (ADR 0151).
    /// </summary>
    [Fact]
    public async Task Handle_AWithheldTraining_IsRefusedAndNothingIsDeleted()
    {
        var training = await new TrainingBuilder().BuildValidAsync();
        training.Withhold(WithholdingReason.Create("Misleading claims.").ShouldBeSuccess()).ShouldBeSuccess();
        _trainingRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<TrainingId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(training);
        var sut = CreateSut();

        var result = await sut.Handle(new DeleteTrainingCommand(training.Id.Value), CancellationToken.None);

        result.ShouldContainError(TrainingErrorCodes.Withheld);
        _trainingRepository.Verify(r => r.Delete(It.IsAny<Training>()), Times.Never);
        _unitOfWork.Verify(uow => uow.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Handle, non existing training, returns not found failure.
    /// </summary>
    [Fact]
    public async Task Handle_NonExistingTraining_ReturnsNotFoundFailure()
    {
        _trainingRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<TrainingId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Training?)null);
        var sut = CreateSut();

        var result = await sut.Handle(new DeleteTrainingCommand(Guid.NewGuid()), CancellationToken.None);

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// Handle, existing training, raises the deletion fact before staging the removal.
    /// </summary>
    /// <remarks>
    /// Deleting used to raise nothing at all, which is why a deleted training stayed in the search
    /// index for ever: the row went, and no consumer was ever told (ADR 0050).
    /// </remarks>
    [Fact]
    public async Task Handle_ExistingTraining_RaisesTheDeletionFact()
    {
        var training = await new TrainingBuilder().BuildWithdrawnAsync();
        training.ClearDomainEvents();
        _trainingRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<TrainingId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(training);

        await CreateSut().Handle(new DeleteTrainingCommand(training.Id.Value), CancellationToken.None);

        training.DomainEvents.Should().ContainSingle(e => e is TrainingDeletedDomainEvent);
    }
}
