using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ChangeSeat;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Validators;

/// <summary>
/// A change of seat refuses each identifier it carries when empty, and says nothing of the seat,
/// whose name the domain parses (ADR 0043, ADR 0046).
/// </summary>
public sealed class ChangeEnrollmentSeatCommandValidatorTests
{
    /// <summary>A change that names its enrollment and its day is valid, whatever seat it asks for.</summary>
    [Fact]
    public async Task ChangeSeat_NamingItsEnrollmentAndItsDay_IsValid_WhateverTheSeat()
    {
        var command = new ChangeEnrollmentSeatCommand
        {
            EnrollmentId = Guid.NewGuid(),
            TrainingOccurrenceId = Guid.NewGuid(),
            Seat = "Balcony"
        };

        var result = await new ChangeEnrollmentSeatCommandValidator().ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    /// <summary>An empty enrollment and an empty occurrence are each refused.</summary>
    [Fact]
    public async Task ChangeSeat_WithEmptyIdentifiers_HasAnErrorForEach()
    {
        var command = new ChangeEnrollmentSeatCommand
        {
            EnrollmentId = Guid.Empty,
            TrainingOccurrenceId = Guid.Empty,
            Seat = "Remote"
        };

        var result = await new ChangeEnrollmentSeatCommandValidator().ValidateAsync(command);

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(
            nameof(ChangeEnrollmentSeatCommand.EnrollmentId),
            nameof(ChangeEnrollmentSeatCommand.TrainingOccurrenceId));
    }
}
