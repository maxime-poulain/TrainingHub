using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.PlanOccurrence;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Validators;

/// <summary>
/// Every identifier a message of the Scheduling context carries is refused empty by its own
/// validator, whatever the HTTP contract refused before it (ADR 0046).
/// </summary>
public sealed class TrainingSessionValidatorTests
{
    /// <summary>A creation that names a training is valid: its own identifier is minted with it.</summary>
    [Fact]
    public async Task Create_NamingATraining_IsValid()
    {
        var command = new CreateTrainingSessionCommand { TrainingId = Guid.NewGuid() };

        var result = await new CreateTrainingSessionCommandValidator().ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    /// <summary>A creation refuses each of its two identifiers when empty.</summary>
    [Fact]
    public async Task Create_WithEmptyIdentifiers_NamesEachOfThem()
    {
        var command = new CreateTrainingSessionCommand { TrainingSessionId = Guid.Empty, TrainingId = Guid.Empty };

        var result = await new CreateTrainingSessionCommandValidator().ValidateAsync(command);

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(
            nameof(CreateTrainingSessionCommand.TrainingSessionId),
            nameof(CreateTrainingSessionCommand.TrainingId));
    }

    /// <summary>A planning that names a session is valid: the occurrence's identifier is minted with it.</summary>
    [Fact]
    public async Task PlanOccurrence_NamingASession_IsValid()
    {
        var command = new PlanTrainingOccurrenceCommand { TrainingSessionId = Guid.NewGuid() };

        var result = await new PlanTrainingOccurrenceCommandValidator().ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    /// <summary>A planning refuses each of its two identifiers when empty.</summary>
    [Fact]
    public async Task PlanOccurrence_WithEmptyIdentifiers_NamesEachOfThem()
    {
        var command = new PlanTrainingOccurrenceCommand
        {
            TrainingSessionId = Guid.Empty,
            TrainingOccurrenceId = Guid.Empty
        };

        var result = await new PlanTrainingOccurrenceCommandValidator().ValidateAsync(command);

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(
            nameof(PlanTrainingOccurrenceCommand.TrainingSessionId),
            nameof(PlanTrainingOccurrenceCommand.TrainingOccurrenceId));
    }

    /// <summary>A read refuses an empty identifier.</summary>
    [Fact]
    public async Task GetById_WithAnEmptyIdentifier_HasError()
    {
        var result = await new GetTrainingSessionByIdQueryValidator().ValidateAsync(
            new GetTrainingSessionByIdQuery(Guid.Empty));

        result.Errors.Should().ContainSingle()
            .Which.PropertyName.Should().Be(nameof(GetTrainingSessionByIdQuery.Id));
    }
}
