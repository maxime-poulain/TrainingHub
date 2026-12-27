using AwesomeAssertions;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.DomainEvents;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.Specifications;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using TrainingHub.Shared.Common.Results;
using Xunit;

namespace TrainingHub.Shared.Catalog.Domain.Tests.Aggregates.TrainingAggregate;

/// <summary>
/// What a trainer may keep as a draft, what a published training may never lack, and the date of
/// its first publication (ADR 0226).
/// </summary>
public sealed class TrainingDraftTests
{
    private const string NeedsDescription = "A published training needs a description.";
    private const string NeedsPrerequisites = "A published training needs prerequisites.";
    private const string NeedsSkills = "A published training needs acquired skills.";
    private const string NeedsTopic = "A published training needs at least one topic.";

    private static readonly DateTimeOffset FirstDay = new(2027, 1, 11, 9, 0, 0, TimeSpan.Zero);

    private static TrainingTitle Title(string value = "Valid Training Title")
        => TrainingTitle.Create(value).ShouldBeSuccess();

    private static TrainingDescription Description()
        => TrainingDescription.Create("Model a domain with the people who live in it.").ShouldBeSuccess();

    private static TrainingPrerequisites Prerequisites()
        => TrainingPrerequisites.Create("Some practice of C#.").ShouldBeSuccess();

    private static AcquiredSkills Skills()
        => AcquiredSkills.Create("Draw the boundary of an aggregate.").ShouldBeSuccess();

    private static Task<Result> EditAsync(
        Training training,
        TrainingDescription? description,
        TrainingPrerequisites? prerequisites,
        AcquiredSkills? acquiredSkills,
        params Topic[] topics)
        => training.EditAsync(
            Title(), description, prerequisites, acquiredSkills, topics, null,
            new TrainingBuilder().CreateTitleCheckerMock().Object);

    private static Task<Result> PublishAsync(Training training, DateTimeOffset now, int published = 0)
    {
        var builder = new TrainingBuilder().WithTrainingsAlreadyPublished(published);
        return training.PublishAsync(
            now, builder.CreateTrainerStandingMock().Object, builder.CreateTrainingCounterMock().Object);
    }

    private static Task<Result<Training>> CreateDraftAsync(TrainingBuilder builder)
        => Training.CreateDraftAsync(
            TrainingId.Generate(), TrainerId.Create(Guid.NewGuid()), Title(),
            null, null, null, [], null,
            builder.CreateTitleCheckerMock().Object,
            builder.CreateTrainerStandingMock().Object,
            builder.CreateTrainerVerificationMock().Object);

    // -- Creating a draft --

    /// <summary>
    /// A title is all a draft needs, and it was never published.
    /// </summary>
    [Fact]
    public async Task CreateDraftAsync_ATitleAlone_IsADraftNeverPublished()
    {
        var training = await new TrainingBuilder().BuildDraftAsync();

        training.Status.Should().Be(TrainingStatus.Draft);
        training.Title.Should().Be(Title());
        training.Description.Should().BeNull();
        training.Prerequisites.Should().BeNull();
        training.AcquiredSkills.Should().BeNull();
        training.Topics.Should().BeEmpty();
        training.IndicativePrice.Should().BeNull();
        training.FirstPublishedOn.Should().BeNull();
        training.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<TrainingCreatedDomainEvent>();
    }

    /// <summary>
    /// A draft holds no place in the quota, so an eleventh training can always be prepared.
    /// </summary>
    [Fact]
    public async Task ADraft_HoldsNoPlaceInTheQuota()
    {
        var training = await new TrainingBuilder().BuildDraftAsync();

        new TrainingCountsTowardTheQuotaSpecification().IsSatisfiedBy(training).Should().BeFalse();
    }

    /// <summary>
    /// A title already used by the trainer refuses a draft as it refuses a published training.
    /// </summary>
    [Fact]
    public async Task CreateDraftAsync_ATitleAlreadyUsed_IsRefused()
    {
        var result = await CreateDraftAsync(new TrainingBuilder().WithTitleAlreadyExists());

        result.ShouldBeFailure().Should().ContainSingle()
            .Which.ErrorCode.Should().Be(TrainingErrorCodes.DuplicateTitle);
    }

    /// <summary>
    /// A suspended trainer creates nothing, a draft included.
    /// </summary>
    [Fact]
    public async Task CreateDraftAsync_ASuspendedTrainer_IsRefused()
    {
        var result = await CreateDraftAsync(new TrainingBuilder().WithSuspendedTrainer().WithUnverifiedTrainer());

        result.ShouldBeFailure().Should().ContainSingle()
            .Which.ErrorCode.Should().Be(TrainingErrorCodes.TrainerSuspended);
    }

    /// <summary>
    /// An unverified trainer creates nothing, a draft included.
    /// </summary>
    [Fact]
    public async Task CreateDraftAsync_AnUnverifiedTrainer_IsRefused()
    {
        var result = await CreateDraftAsync(new TrainingBuilder().WithUnverifiedTrainer());

        result.ShouldBeFailure().Should().ContainSingle()
            .Which.ErrorCode.Should().Be(TrainingErrorCodes.TrainerUnverified);
    }

    // -- What a published training may never lack --

    /// <summary>
    /// Creating a training at once names everything that is missing, and not the price.
    /// </summary>
    [Fact]
    public async Task CreateAsync_NothingButATitle_NamesEverythingMissing()
    {
        var builder = new TrainingBuilder();

        var result = await Training.CreateAsync(
            TrainingId.Generate(), TrainerId.Create(Guid.NewGuid()), Title(),
            null, null, null, [], null, FirstDay,
            builder.CreateTitleCheckerMock().Object,
            builder.CreateTrainingCounterMock().Object,
            builder.CreateTrainerStandingMock().Object,
            builder.CreateTrainerVerificationMock().Object);

        var errors = result.ShouldBeFailure();
        errors.Should().OnlyContain(e => e.ErrorCode == TrainingErrorCodes.Incomplete);
        errors.Select(e => e.ErrorMessage).Should()
            .Equal(NeedsDescription, NeedsPrerequisites, NeedsSkills, NeedsTopic);
    }

    /// <summary>
    /// Publishing an unfinished draft names everything that is missing and leaves it a draft.
    /// </summary>
    [Fact]
    public async Task PublishAsync_AnUnfinishedDraft_NamesEverythingMissingAndChangesNothing()
    {
        var training = await new TrainingBuilder().BuildDraftAsync();
        training.ClearDomainEvents();

        var result = await PublishAsync(training, FirstDay);

        var errors = result.ShouldBeFailure();
        errors.Should().OnlyContain(e => e.ErrorCode == TrainingErrorCodes.Incomplete);
        errors.Select(e => e.ErrorMessage).Should()
            .Equal(NeedsDescription, NeedsPrerequisites, NeedsSkills, NeedsTopic);
        training.Status.Should().Be(TrainingStatus.Draft);
        training.FirstPublishedOn.Should().BeNull();
        training.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// A published training refuses the edit that would empty one part, and keeps what it had.
    /// </summary>
    /// <param name="emptied">The part the edit leaves out.</param>
    /// <param name="message">What the refusal says.</param>
    [Theory]
    [InlineData(nameof(Training.Description), NeedsDescription)]
    [InlineData(nameof(Training.Prerequisites), NeedsPrerequisites)]
    [InlineData(nameof(Training.AcquiredSkills), NeedsSkills)]
    [InlineData(nameof(Training.Topics), NeedsTopic)]
    public async Task EditAsync_APublishedTrainingLosingOnePart_IsRefusedWhole(string emptied, string message)
    {
        var training = await new TrainingBuilder().BuildValidAsync();
        var (description, prerequisites, skills) = (training.Description, training.Prerequisites, training.AcquiredSkills);
        training.ClearDomainEvents();

        var result = await EditAsync(
            training,
            emptied == nameof(Training.Description) ? null : Description(),
            emptied == nameof(Training.Prerequisites) ? null : Prerequisites(),
            emptied == nameof(Training.AcquiredSkills) ? null : Skills(),
            emptied == nameof(Training.Topics) ? [] : [Topic.Marketing]);

        var error = result.ShouldBeFailure().Should().ContainSingle().Which;
        error.ErrorCode.Should().Be(TrainingErrorCodes.Incomplete);
        error.ErrorMessage.Should().Be(message);
        training.Description.Should().Be(description);
        training.Prerequisites.Should().Be(prerequisites);
        training.AcquiredSkills.Should().Be(skills);
        training.Topics.Should().Equal(Topic.Programming);
        training.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// A draft may lose everything but its title.
    /// </summary>
    [Fact]
    public async Task EditAsync_ADraft_MayBeEmptied()
    {
        var training = await new TrainingBuilder().BuildWithdrawnAsync();

        (await EditAsync(training, null, null, null)).ShouldBeSuccess();

        training.Description.Should().BeNull();
        training.Prerequisites.Should().BeNull();
        training.AcquiredSkills.Should().BeNull();
        training.Topics.Should().BeEmpty();
        training.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<TrainingEditedDomainEvent>();
    }

    /// <summary>
    /// A withheld training is not on offer, so its owner may save it unfinished while they repair it.
    /// </summary>
    [Fact]
    public async Task EditAsync_AWithheldTraining_MayBeUnfinished()
    {
        var training = await new TrainingBuilder().BuildValidAsync();
        training.Withhold(WithholdingReason.Create("Misleading claims.").ShouldBeSuccess()).ShouldBeSuccess();

        (await EditAsync(training, null, Prerequisites(), Skills())).ShouldBeSuccess();

        training.Status.Should().Be(TrainingStatus.Withheld);
        training.Description.Should().BeNull();
    }

    // -- Publishing a draft --

    /// <summary>
    /// A finished draft is published, and that instant is its first publication.
    /// </summary>
    [Fact]
    public async Task PublishAsync_AFinishedDraft_IsPublishedAndDated()
    {
        var training = await new TrainingBuilder().BuildDraftAsync();
        (await EditAsync(training, Description(), Prerequisites(), Skills(), Topic.Programming)).ShouldBeSuccess();
        training.ClearDomainEvents();

        (await PublishAsync(training, FirstDay, Training.MaximumPerTrainer - 1)).ShouldBeSuccess();

        training.Status.Should().Be(TrainingStatus.Published);
        training.FirstPublishedOn.Should().Be(FirstDay);
        training.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<TrainingPublishedDomainEvent>();
    }

    /// <summary>
    /// A training created at once was first published the instant it was created.
    /// </summary>
    [Fact]
    public async Task CreateAsync_DatesTheFirstPublication()
    {
        var training = await new TrainingBuilder().At(FirstDay).BuildValidAsync();

        training.FirstPublishedOn.Should().Be(FirstDay);
    }

    /// <summary>
    /// Taken back to a draft and published again, a training keeps the date of its first publication:
    /// it is back, not new.
    /// </summary>
    [Fact]
    public async Task PublishAsync_ATrainingAlreadyPublishedOnce_KeepsItsFirstDate()
    {
        var training = await new TrainingBuilder().At(FirstDay).BuildValidAsync();

        training.Unpublish().ShouldBeSuccess();
        training.FirstPublishedOn.Should().Be(FirstDay, "a draft remembers that it was offered");
        (await PublishAsync(training, FirstDay.AddDays(60))).ShouldBeSuccess();

        training.FirstPublishedOn.Should().Be(FirstDay);
    }
}
