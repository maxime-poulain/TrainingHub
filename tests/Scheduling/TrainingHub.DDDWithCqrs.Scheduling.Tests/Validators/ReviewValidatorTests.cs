using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainerId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainingId;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Validators;

/// <summary>Direct query dispatch refuses an empty identifier, as both HTTP routes do.</summary>
public sealed class ReviewValidatorTests
{
    /// <summary>The reviews of a training name the training.</summary>
    [Fact]
    public async Task TheReviewsOfATraining_NameTheTraining()
    {
        var validator = new GetReviewsByTrainingIdQueryValidator();

        (await validator.ValidateAsync(new GetReviewsByTrainingIdQuery())).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be(nameof(GetReviewsByTrainingIdQuery.TrainingId));
        (await validator.ValidateAsync(new GetReviewsByTrainingIdQuery { TrainingId = Guid.NewGuid() })).IsValid.Should().BeTrue();
    }

    /// <summary>The reviews of a trainer name the trainer.</summary>
    [Fact]
    public async Task TheReviewsOfATrainer_NameTheTrainer()
    {
        var validator = new GetReviewsByTrainerIdQueryValidator();

        (await validator.ValidateAsync(new GetReviewsByTrainerIdQuery())).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be(nameof(GetReviewsByTrainerIdQuery.TrainerId));
        (await validator.ValidateAsync(new GetReviewsByTrainerIdQuery { TrainerId = Guid.NewGuid() })).IsValid.Should().BeTrue();
    }
}
