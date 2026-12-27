using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Edit;
using TrainingHub.Shared;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using Moq;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Tests.Handlers;

/// <summary>
/// Behavior covered for <c>EditTrainingCommandHandler</c>.
/// </summary>
public sealed class EditTrainingCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 9, 0, 0, TimeSpan.Zero);
    private readonly Mock<TimeProvider> _clock = new();
    private readonly Mock<ICatalogQuotaLock> _quota = new();
    private readonly Mock<ITrainingRepository> _trainingRepository = new();
    private readonly Mock<IUniquenessTitleChecker> _titleChecker = new();

    /// <summary>
    /// Edit training command handler tests.
    /// </summary>
    public EditTrainingCommandHandlerTests()
    {
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Now);
        _trainingRepository
            .Setup(repository => repository.LockQuotaAsync(It.IsAny<TrainerId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(_quota.Object);
        _titleChecker
            .Setup(c => c.TitleForTrainerExistsAsync(
                It.IsAny<TrainingTitle>(),
                It.IsAny<TrainerId>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
    }

    private readonly Mock<ITrainerStanding> _trainerStanding = new();
    private readonly Mock<ITrainingCounter> _trainingCounter = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private EditTrainingCommandHandler CreateSut() =>
        new(_trainingRepository.Object, _titleChecker.Object, _trainerStanding.Object, _trainingCounter.Object, _clock.Object, _unitOfWork.Object);

    /// <summary>
    /// Handle, valid command, returns success and calls save.
    /// </summary>
    [Fact]
    public async Task Handle_ValidCommand_ReturnsSuccessAndCallsSave()
    {
        var training = await new TrainingBuilder().BuildValidAsync();
        _trainingRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<TrainingId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(training);
        var sut = CreateSut();

        var command = new EditTrainingCommand
        {
            TrainingId = training.Id.Value,
            Title = "Updated Training Title",
            Description = "Updated description",
            Prerequisites = "Updated prerequisites",
            AcquiredSkills = "Updated acquired skills",
            Topics = ["Programming"]
        };

        var result = await sut.Handle(command, CancellationToken.None);

        result.ShouldBeSuccess();
        _trainingRepository.Verify(r => r.Update(training), Times.Once);
        _unitOfWork.Verify(
            uow => uow.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);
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

        var command = new EditTrainingCommand
        {
            TrainingId = Guid.NewGuid(),
            Title = "Some Title",
            Description = "Description",
            Prerequisites = "Prerequisites",
            AcquiredSkills = "Skills",
            Topics = ["Programming"]
        };

        var result = await sut.Handle(command, CancellationToken.None);

        result.ShouldContainError(ErrorCodes.NotFound);
        _trainingRepository.Verify(r => r.Update(It.IsAny<Training>()), Times.Never);
        _unitOfWork.Verify(
            uow => uow.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    /// Handle, invalid domain data, returns failure and does not save.
    /// </summary>
    [Fact]
    public async Task Handle_InvalidDomainData_ReturnsFailureAndDoesNotSave()
    {
        var training = await new TrainingBuilder().BuildValidAsync();
        _trainingRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<TrainingId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(training);
        var sut = CreateSut();

        var command = new EditTrainingCommand
        {
            TrainingId = training.Id.Value,
            Title = "AB", // too short - domain rejects (min 3)
            Description = "A valid description",
            Prerequisites = "Valid prerequisites",
            AcquiredSkills = "Valid skills",
            Topics = ["Programming"]
        };

        var result = await sut.Handle(command, CancellationToken.None);

        result.ShouldBeFailure();
        _trainingRepository.Verify(r => r.Update(It.IsAny<Training>()), Times.Never);
        _unitOfWork.Verify(
            uow => uow.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    /// Handle, a lost uniqueness race at save, answers duplicate title, as a creation does
    /// (ADR 0099).
    /// </summary>
    [Fact]
    public async Task Handle_ALostUniquenessRaceAtSave_AnswersDuplicateTitle()
    {
        var training = await new TrainingBuilder().BuildValidAsync();
        _trainingRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<TrainingId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(training);
        _unitOfWork
            .Setup(uow => uow.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UniqueConstraintViolationException("duplicate", new InvalidOperationException()));
        var sut = CreateSut();

        var command = new EditTrainingCommand
        {
            TrainingId = training.Id.Value,
            Title = "Updated Training Title",
            Description = "Updated description",
            Prerequisites = "Updated prerequisites",
            AcquiredSkills = "Updated acquired skills",
            Topics = ["Programming"]
        };

        var result = await sut.Handle(command, CancellationToken.None);

        result.ShouldContainError(TrainingErrorCodes.DuplicateTitle);
    }

    /// <summary>
    /// Handle, duplicate title, returns failure.
    /// </summary>
    [Fact]
    public async Task Handle_DuplicateTitle_ReturnsFailure()
    {
        var training = await new TrainingBuilder().BuildValidAsync();
        _trainingRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<TrainingId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(training);
        _titleChecker
            .Setup(c => c.TitleForTrainerExistsAsync(
                It.IsAny<TrainingTitle>(),
                It.IsAny<TrainerId>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var sut = CreateSut();

        var command = new EditTrainingCommand
        {
            TrainingId = training.Id.Value,
            Title = "A Different Title",
            Description = "Description",
            Prerequisites = "Prerequisites",
            AcquiredSkills = "Skills",
            Topics = ["Programming"]
        };

        var result = await sut.Handle(command, CancellationToken.None);

        result.ShouldBeFailure();
        _trainingRepository.Verify(r => r.Update(It.IsAny<Training>()), Times.Never);
        _unitOfWork.Verify(
            uow => uow.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // -- The status (ADR 0226) --

    /// <summary>
    /// Handle, a draft without a status, keeps the title and stays an unfinished draft.
    /// </summary>
    [Fact]
    public async Task Handle_ADraftWithoutAStatus_StaysADraftWithBlankTextAsNone()
    {
        var training = Given(await new TrainingBuilder().BuildDraftAsync());

        var result = await CreateSut().Handle(
            Edition(training, status: null, text: "  ", topics: []), CancellationToken.None);

        result.ShouldBeSuccess();
        training.Title.Value.Should().Be("Updated Title Here");
        training.Description.Should().BeNull();
        training.Status.Should().Be(TrainingStatus.Draft);
        ShouldHaveSavedOnce(training);
        ShouldNotHaveLockedTheQuota();
    }

    /// <summary>
    /// Handle, a published training, with or without naming its status, stays on offer and waits
    /// for no quota lock, since it already holds its place.
    /// </summary>
    /// <param name="named">Whether the request names <c>Published</c> or leaves the status out.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_APublishedTrainingKeptPublished_StaysOnOfferWithTheCorrection(bool named)
    {
        var training = Given(await new TrainingBuilder().BuildValidAsync());
        _trainingCounter
            .Setup(c => c.CountForTrainerAsync(It.IsAny<TrainerId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Training.MaximumPerTrainer);
        var firstPublishedOn = training.FirstPublishedOn;

        var result = await CreateSut().Handle(
            Edition(training, named ? "Published" : null), CancellationToken.None);

        result.ShouldBeSuccess();
        training.Status.Should().Be(TrainingStatus.Published);
        training.Description!.Value.Should().Be("Updated text");
        training.FirstPublishedOn.Should().Be(firstPublishedOn);
        ShouldHaveSavedOnce(training);
        ShouldNotHaveLockedTheQuota();
    }

    /// <summary>
    /// Handle, a published training losing its content, is refused naming what is missing and
    /// keeps what visitors read.
    /// </summary>
    [Fact]
    public async Task Handle_APublishedTrainingLosingItsContent_IsRefusedAndKeepsItsContent()
    {
        var training = Given(await new TrainingBuilder().BuildValidAsync());
        var prerequisites = training.Prerequisites;

        var result = await CreateSut().Handle(
            Edition(training, status: null, text: null, topics: []), CancellationToken.None);

        ShouldNameEveryMissingPart(result.ShouldBeFailure());
        training.Prerequisites.Should().Be(prerequisites);
        ShouldHaveSavedNothing();
    }

    /// <summary>
    /// Handle, a draft completed and published at once, is on offer with what the trainer wrote,
    /// under the quota lock of its owner, committed after the one save.
    /// </summary>
    [Fact]
    public async Task Handle_ADraftCompletedAndPublished_SavesBothInOneOperation()
    {
        var training = Given(await new TrainingBuilder().BuildDraftAsync());
        var steps = new List<string>();
        _trainingRepository
            .Setup(r => r.LockQuotaAsync(training.TrainerId, It.IsAny<CancellationToken>()))
            .Callback(() => steps.Add("lock")).ReturnsAsync(_quota.Object);
        _trainingCounter
            .Setup(c => c.CountForTrainerAsync(training.TrainerId, It.IsAny<CancellationToken>()))
            .Callback(() => steps.Add("count")).ReturnsAsync(Training.MaximumPerTrainer - 1);
        _unitOfWork
            .Setup(uow => uow.SaveChangesAsync(It.IsAny<CancellationToken>())).Callback(() => steps.Add("save"));
        _quota
            .Setup(quota => quota.CommitAsync(It.IsAny<CancellationToken>())).Callback(() => steps.Add("commit"));

        var result = await CreateSut().Handle(
            Edition(training, "Published"), CancellationToken.None);

        result.ShouldBeSuccess();
        training.Status.Should().Be(TrainingStatus.Published);
        training.Description!.Value.Should().Be("Updated text");
        training.FirstPublishedOn.Should().Be(Now);
        steps.Should().Equal("lock", "count", "save", "commit");
    }

    /// <summary>
    /// Handle, a draft published while still incomplete, is refused naming every missing part and
    /// saves nothing, not even the content.
    /// </summary>
    [Fact]
    public async Task Handle_AnIncompleteDraftToPublish_NamesEveryMissingPartAndDoesNotSave()
    {
        var training = Given(await new TrainingBuilder().BuildDraftAsync());

        var result = await CreateSut().Handle(
            Edition(training, "Published", text: null, topics: []), CancellationToken.None);

        ShouldNameEveryMissingPart(result.ShouldBeFailure());
        training.Status.Should().Be(TrainingStatus.Draft);
        ShouldHaveSavedNothing();
        _quota.Verify(quota => quota.DisposeAsync(), Times.Once);
    }

    /// <summary>
    /// Handle, a draft published into a full catalog, is refused and saves nothing.
    /// </summary>
    [Fact]
    public async Task Handle_ADraftPublishedIntoAFullCatalog_IsRefusedAndDoesNotSave()
    {
        var training = Given(await new TrainingBuilder().BuildDraftAsync());
        _trainingCounter
            .Setup(c => c.CountForTrainerAsync(It.IsAny<TrainerId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Training.MaximumPerTrainer);

        var result = await CreateSut().Handle(
            Edition(training, "Published"), CancellationToken.None);

        result.ShouldContainError(TrainingErrorCodes.CatalogFull);
        training.Status.Should().Be(TrainingStatus.Draft);
        ShouldHaveSavedNothing();
        _quota.Verify(quota => quota.DisposeAsync(), Times.Once);
    }

    /// <summary>
    /// Handle, a published training taken back to a draft with emptied fields, saves the changes
    /// in progress with the move, in one operation and without a quota lock.
    /// </summary>
    [Fact]
    public async Task Handle_APublishedTrainingBackToADraft_SavesTheEmptiedFieldsWithIt()
    {
        var training = Given(await new TrainingBuilder().BuildValidAsync());

        var result = await CreateSut().Handle(
            Edition(training, "Draft", text: null, topics: []), CancellationToken.None);

        result.ShouldBeSuccess();
        training.Status.Should().Be(TrainingStatus.Draft);
        training.Prerequisites.Should().BeNull();
        training.Topics.Should().BeEmpty();
        ShouldHaveSavedOnce(training);
        ShouldNotHaveLockedTheQuota();
    }

    /// <summary>
    /// Handle, a published training taken back to a draft under a title already taken, saves
    /// neither the title nor the move.
    /// </summary>
    [Fact]
    public async Task Handle_BackToADraftUnderATakenTitle_SavesNothing()
    {
        var training = Given(await new TrainingBuilder().BuildValidAsync());
        _titleChecker
            .Setup(c => c.TitleForTrainerExistsAsync(
                It.IsAny<TrainingTitle>(), It.IsAny<TrainerId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await CreateSut().Handle(
            Edition(training, "Draft"), CancellationToken.None);

        result.ShouldContainError(TrainingErrorCodes.DuplicateTitle);
        ShouldHaveSavedNothing();
    }

    /// <summary>
    /// Handle, a withheld training moved by its trainer either way, is refused and stays withheld
    /// (ADR 0052).
    /// </summary>
    /// <param name="status">The status the trainer asks for.</param>
    [Theory]
    [InlineData("Draft")]
    [InlineData("Published")]
    public async Task Handle_AWithheldTrainingToAnyStatus_IsRefusedAndStaysWithheld(string status)
    {
        var withheld = await new TrainingBuilder().BuildValidAsync();
        withheld.Withhold(WithholdingReason.Create("Reported as misleading.").ShouldBeSuccess()).ShouldBeSuccess();
        var training = Given(withheld);

        var result = await CreateSut().Handle(
            Edition(training, status), CancellationToken.None);

        result.ShouldContainError(TrainingErrorCodes.Withheld);
        training.Status.Should().Be(TrainingStatus.Withheld);
        ShouldHaveSavedNothing();
    }

    /// <summary>
    /// Handle, a draft published by a request that loses the race at save, answers the version
    /// conflict and leaves the quota uncommitted.
    /// </summary>
    [Fact]
    public async Task Handle_APublicationLosingTheRaceAtSave_AnswersTheConflictWithoutCommittingTheQuota()
    {
        var training = Given(await new TrainingBuilder().BuildDraftAsync());
        _unitOfWork
            .Setup(uow => uow.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyConflictException("conflict", new InvalidOperationException("inner")));

        var result = await CreateSut().Handle(
            Edition(training, "Published"), CancellationToken.None);

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        _quota.Verify(quota => quota.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        _quota.Verify(quota => quota.DisposeAsync(), Times.Once);
    }

    private static EditTrainingCommand Edition(
        Training training, string? status, string? text = "Updated text", List<string>? topics = null) => new()
        {
            TrainingId = training.Id.Value,
            ExpectedVersion = training.RowVersion,
            Title = "Updated Title Here",
            Description = text,
            Prerequisites = text,
            AcquiredSkills = text,
            Topics = topics ?? ["Design"],
            Status = status
        };

    private Training Given(Training training)
    {
        _trainingRepository
            .Setup(r => r.GetByIdAsync(training.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(training);

        return training;
    }

    private void ShouldHaveSavedOnce(Training training)
    {
        _trainingRepository.Verify(r => r.Update(training), Times.Once);
        _unitOfWork.Verify(uow => uow.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private void ShouldHaveSavedNothing()
    {
        _trainingRepository.Verify(r => r.Update(It.IsAny<Training>()), Times.Never);
        _unitOfWork.Verify(uow => uow.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        _quota.Verify(quota => quota.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private void ShouldNotHaveLockedTheQuota() =>
        _trainingRepository.Verify(
            r => r.LockQuotaAsync(It.IsAny<TrainerId>(), It.IsAny<CancellationToken>()), Times.Never);

    private static void ShouldNameEveryMissingPart(IReadOnlyErrorCollection errors)
    {
        errors.Should().HaveCount(4).And.OnlyContain(error => error.ErrorCode == TrainingErrorCodes.Incomplete);
        errors.Select(error => error.ErrorMessage).Should().OnlyHaveUniqueItems("each missing part is named");
    }
}
