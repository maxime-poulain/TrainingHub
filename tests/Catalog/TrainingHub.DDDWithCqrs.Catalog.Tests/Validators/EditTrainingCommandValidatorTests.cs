using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Edit;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Tests.Validators;

/// <summary>
/// Behavior covered for <c>EditTrainingCommandValidator</c>.
/// </summary>
public sealed class EditTrainingCommandValidatorTests
{
    private readonly EditTrainingCommandValidator _sut = new();

    /// <summary>
    /// Validate, valid command, is valid.
    /// </summary>
    [Fact]
    public async Task Validate_ValidCommand_IsValid()
    {
        var command = new EditTrainingCommand
        {
            TrainingId = Guid.NewGuid(),
            Title = "Advanced C# Patterns",
            Topics = ["Programming"],
            Description = "Description",
            Prerequisites = "Prerequisites",
            AcquiredSkills = "Skills"
        };

        var result = await _sut.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    /// <summary>
    /// Validate, empty training id, has error.
    /// </summary>
    [Fact]
    public async Task Validate_EmptyTrainingId_HasError()
    {
        var command = new EditTrainingCommand
        {
            TrainingId = Guid.Empty,
            Title = "Valid Title",
            Topics = ["Programming"],
            Description = "Description",
            Prerequisites = "Prerequisites",
            AcquiredSkills = "Skills"
        };

        var result = await _sut.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "TrainingId");
    }

    /// <summary>
    /// Validate, the two statuses a trainer chooses or none, are valid, unlike any other name
    /// (ADR 0226).
    /// </summary>
    /// <param name="status">The status the command names.</param>
    /// <param name="accepted">Whether a trainer may ask for it.</param>
    [Theory]
    [InlineData(null, true)]
    [InlineData("Draft", true)]
    [InlineData("Published", true)]
    [InlineData("Withheld", false)]
    [InlineData("Unpublished", false)]
    [InlineData("draft", false)]
    [InlineData("", false)]
    public async Task Validate_AStatus_IsOneATrainerChooses(string? status, bool accepted)
    {
        var result = await _sut.ValidateAsync(new EditTrainingCommand
        {
            TrainingId = Guid.NewGuid(),
            Title = "Docker basics",
            Status = status
        });

        result.IsValid.Should().Be(accepted);
        result.Errors.Select(error => error.PropertyName).Should().Equal(accepted ? [] : ["Status"]);
    }
}
