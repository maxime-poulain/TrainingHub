using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.ChangeVenue;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.GiveUp;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.RequestReturn;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.TakeBack;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Factories;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Validators;

/// <summary>
/// What an organizer decides about one class names the class, the start they read and why; which
/// causes and places exist stays the domain's to say (ADR 0043, ADR 0046, ADR 0194, ADR 0195).
/// </summary>
public sealed class OccurrenceDecisionValidatorTests
{
    private static readonly DateTimeOffset Start = new(2027, 3, 15, 8, 0, 0, TimeSpan.Zero);
    private static readonly TrainingLocationParts Place = new() { Street = "Rue Haute 5", PostalCode = "1000", City = "Brussels" };

    /// <summary>A cancellation that names its class is valid, whatever cause it gives.</summary>
    [Fact]
    public async Task Cancel_NamingItsClass_IsValid_WhateverTheCause()
    {
        var command = new CancelOccurrenceCommand(new CancelOccurrenceRequest(Guid.NewGuid(), Guid.NewGuid(), Start, "Eclipse", null), false);

        (await new CancelOccurrenceCommandValidator().ValidateAsync(command)).IsValid.Should().BeTrue();
    }

    /// <summary>Each part a cancellation leaves out is refused by its own name.</summary>
    [Fact]
    public async Task Cancel_LeavingEverythingOut_HasAnErrorForEach()
    {
        var command = new CancelOccurrenceCommand(new CancelOccurrenceRequest(Guid.Empty, Guid.Empty, default, "", null), true);

        var result = await new CancelOccurrenceCommandValidator().ValidateAsync(command);

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(
            "Cancellation.TrainingSessionId", "Cancellation.OccurrenceId", "Cancellation.ExpectedStart", "Cancellation.Cause");
    }

    /// <summary>A move that names its class, its place and its reason is valid, whatever the seats.</summary>
    [Fact]
    public async Task ChangeVenue_NamingItsClassAndPlace_IsValid_WhateverTheSeats()
    {
        var command = new ChangeOccurrenceVenueCommand(
            new ChangeOccurrenceVenueRequest(Guid.NewGuid(), Guid.NewGuid(), Start, Place, 0, "Burst pipe."), false);

        (await new ChangeOccurrenceVenueCommandValidator().ValidateAsync(command)).IsValid.Should().BeTrue();
    }

    /// <summary>Each part a move leaves out is refused by its own name.</summary>
    [Fact]
    public async Task ChangeVenue_LeavingEverythingOut_HasAnErrorForEach()
    {
        var command = new ChangeOccurrenceVenueCommand(
            new ChangeOccurrenceVenueRequest(Guid.Empty, Guid.Empty, default, null!, 20, ""), true);

        var result = await new ChangeOccurrenceVenueCommandValidator().ValidateAsync(command);

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(
            "Move.TrainingSessionId", "Move.OccurrenceId", "Move.ExpectedStart", "Move.Place", "Move.Reason");
    }

    /// <summary>
    /// A trainer names the class and the start they read, whether they take it back, ask for it or give up one
    /// they agreed to teach.
    /// </summary>
    [Fact]
    public async Task OwnClass_IsValidOnlyWhenNamed()
    {
        var named = new OwnClassRequest(Guid.NewGuid(), Guid.NewGuid(), Start);
        var empty = new OwnClassRequest(Guid.Empty, Guid.Empty, default);
        string[] parts = ["Class.TrainingSessionId", "Class.OccurrenceId", "Class.ExpectedStart"];

        (await new TakeBackAbsenceCommandValidator().ValidateAsync(new TakeBackAbsenceCommand(named, true))).IsValid.Should().BeTrue();
        (await new RequestClassReturnCommandValidator().ValidateAsync(new RequestClassReturnCommand(named))).IsValid.Should().BeTrue();
        (await new GiveUpClassCommandValidator().ValidateAsync(new GiveUpClassCommand(named))).IsValid.Should().BeTrue();
        (await new TakeBackAbsenceCommandValidator().ValidateAsync(new TakeBackAbsenceCommand(empty, true)))
            .Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(parts);
        (await new RequestClassReturnCommandValidator().ValidateAsync(new RequestClassReturnCommand(empty)))
            .Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(parts);
        (await new GiveUpClassCommandValidator().ValidateAsync(new GiveUpClassCommand(empty)))
            .Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(parts);
    }
}
