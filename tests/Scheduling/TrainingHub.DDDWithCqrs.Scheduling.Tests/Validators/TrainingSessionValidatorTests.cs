using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.AddOccurrences;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetOccurrencePreview;
using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeDelivery;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeEnrollmentPeriod;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeMinimumParticipants;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.PlanOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Unpublish;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Validators;

/// <summary>
/// Every identifier a message of the Scheduling context carries is refused empty by its own
/// validator, whatever the HTTP contract refused before it (ADR 0046).
/// </summary>
public sealed class TrainingSessionValidatorTests
{
    /// <summary>Even direct dispatch refuses a missing session and an invalid count or selection.</summary>
    [Fact]
    public async Task RepeatedOccurrences_ValidateTheSessionAndSelection()
    {
        var query = new GetOccurrencePreviewByTrainingSessionIdQuery(Guid.Empty, new(default, default, default, 0, "Weekly"));
        var command = new AddTrainingOccurrencesCommand(Guid.Empty, new([]));

        var preview = await new GetOccurrencePreviewByTrainingSessionIdQueryValidator().ValidateAsync(query);
        var confirmation = await new AddTrainingOccurrencesCommandValidator().ValidateAsync(command);

        preview.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("TrainingSessionId", "Preview");
        confirmation.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("TrainingSessionId", "Selection");
    }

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

    /// <summary>A delivery change naming a session is valid: what it describes is the domain's to judge.</summary>
    [Fact]
    public async Task ChangeDelivery_NamingASession_IsValid()
    {
        var command = new ChangeTrainingSessionDeliveryCommand { TrainingSessionId = Guid.NewGuid(), Mode = "Remote" };

        var result = await new ChangeTrainingSessionDeliveryCommandValidator().ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    /// <summary>A delivery change refuses an empty session identifier.</summary>
    [Fact]
    public async Task ChangeDelivery_WithAnEmptyIdentifier_HasError()
    {
        var result = await new ChangeTrainingSessionDeliveryCommandValidator().ValidateAsync(
            new ChangeTrainingSessionDeliveryCommand { TrainingSessionId = Guid.Empty, Mode = "Remote" });

        result.Errors.Should().ContainSingle()
            .Which.PropertyName.Should().Be(nameof(ChangeTrainingSessionDeliveryCommand.TrainingSessionId));
    }

    /// <summary>An enrollment period change refuses an empty session identifier.</summary>
    [Fact]
    public async Task ChangeEnrollmentPeriod_WithAnEmptyIdentifier_HasError()
    {
        var result = await new ChangeTrainingSessionEnrollmentPeriodCommandValidator().ValidateAsync(
            new ChangeTrainingSessionEnrollmentPeriodCommand { TrainingSessionId = Guid.Empty });

        result.Errors.Should().ContainSingle()
            .Which.PropertyName.Should().Be(nameof(ChangeTrainingSessionEnrollmentPeriodCommand.TrainingSessionId));
    }

    /// <summary>A minimum change refuses an empty session identifier.</summary>
    [Fact]
    public async Task ChangeMinimumParticipants_WithAnEmptyIdentifier_HasError()
    {
        var result = await new ChangeTrainingSessionMinimumParticipantsCommandValidator().ValidateAsync(
            new ChangeTrainingSessionMinimumParticipantsCommand { TrainingSessionId = Guid.Empty, MinimumParticipants = 6 });

        result.Errors.Should().ContainSingle()
            .Which.PropertyName.Should().Be(nameof(ChangeTrainingSessionMinimumParticipantsCommand.TrainingSessionId));
    }

    /// <summary>A publication refuses an empty session identifier.</summary>
    [Fact]
    public async Task Publish_WithAnEmptyIdentifier_HasError()
    {
        var result = await new PublishTrainingSessionCommandValidator().ValidateAsync(
            new PublishTrainingSessionCommand { TrainingSessionId = Guid.Empty });

        result.Errors.Should().ContainSingle()
            .Which.PropertyName.Should().Be(nameof(PublishTrainingSessionCommand.TrainingSessionId));
    }

    /// <summary>An unpublication refuses an empty session identifier.</summary>
    [Fact]
    public async Task Unpublish_WithAnEmptyIdentifier_HasError()
    {
        var result = await new UnpublishTrainingSessionCommandValidator().ValidateAsync(
            new UnpublishTrainingSessionCommand { TrainingSessionId = Guid.Empty });

        result.Errors.Should().ContainSingle()
            .Which.PropertyName.Should().Be(nameof(UnpublishTrainingSessionCommand.TrainingSessionId));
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
