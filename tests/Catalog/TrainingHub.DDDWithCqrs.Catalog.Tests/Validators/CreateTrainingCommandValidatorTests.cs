using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Create;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Tests.Validators;

/// <summary>
/// Behavior covered for <c>CreateTrainingCommandValidator</c>.
/// </summary>
public sealed class CreateTrainingCommandValidatorTests
{
    private readonly CreateTrainingCommandValidator _sut = new();

    /// <summary>
    /// Validate, empty training id, has error (ADR 0046).
    /// </summary>
    [Fact]
    public async Task Validate_EmptyTrainingId_HasError()
    {
        var result = await _sut.ValidateAsync(
            new CreateTrainingCommand { TrainingId = Guid.Empty, Title = "Docker basics" });

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be("TrainingId");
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
        var result = await _sut.ValidateAsync(new CreateTrainingCommand { Title = "Docker basics", Status = status });

        result.IsValid.Should().Be(accepted);
        result.Errors.Select(error => error.PropertyName).Should().Equal(accepted ? [] : ["Status"]);
    }
}
