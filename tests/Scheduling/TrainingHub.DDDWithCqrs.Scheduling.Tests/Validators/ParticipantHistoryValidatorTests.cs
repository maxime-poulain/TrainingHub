using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Validators;

/// <summary>Direct query dispatch enforces the same constraints as both HTTP routes.</summary>
public sealed class ParticipantHistoryValidatorTests
{
    /// <summary>Each name must be supplied and fit the account holder's name limit.</summary>
    [Theory]
    [InlineData(" ", "Lovelace", "Firstname")]
    [InlineData("Ada", "", "Lastname")]
    public async Task SearchRejectsAnIncompleteName(string firstname, string lastname, string missingField)
    {
        var result = await new SearchEnrolledParticipantsQueryValidator().ValidateAsync(
            new SearchEnrolledParticipantsQuery { Firstname = firstname, Lastname = lastname });

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(missingField);
    }

    /// <summary>The name length is bounded independently for each part.</summary>
    [Theory]
    [InlineData(50, 0)]
    [InlineData(51, 2)]
    public async Task SearchBoundsBothParts(int length, int errors)
    {
        var result = await new SearchEnrolledParticipantsQueryValidator().ValidateAsync(
            new SearchEnrolledParticipantsQuery { Firstname = new string('A', length), Lastname = new string('B', length) });

        result.Errors.Should().HaveCount(errors);
    }

    /// <summary>An empty identifier cannot select a participant.</summary>
    [Fact]
    public async Task HistoryRequiresAParticipant()
    {
        var validator = new GetParticipantHistoryByParticipantIdQueryValidator();
        var result = await validator.ValidateAsync(new GetParticipantHistoryByParticipantIdQuery());

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(nameof(GetParticipantHistoryByParticipantIdQuery.ParticipantId));
        (await validator.ValidateAsync(new GetParticipantHistoryByParticipantIdQuery { ParticipantId = Guid.NewGuid() }))
            .IsValid.Should().BeTrue();
    }
}
