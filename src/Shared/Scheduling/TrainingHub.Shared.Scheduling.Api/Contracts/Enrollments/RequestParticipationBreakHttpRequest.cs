using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TrainingHub.Shared.Api.Contracts;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>The body of <c>POST /Enrollment/{enrollmentId}/participation-break</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RequestParticipationBreakHttpRequest : IValidatableObject
{
    /// <summary>
    /// The classes to miss: every one the participant holds from the first missed until the return.
    /// </summary>
    [Required, MinLength(1)]
    public required List<BreakOccurrenceHttpRequest> Occurrences { get; init; }

    /// <summary>The class the participant comes back for. A break without a return is a departure.</summary>
    [Required]
    public required BreakOccurrenceHttpRequest ReturnOccurrence { get; init; }

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Occurrences.Exists(occurrence => occurrence is null))
        {
            yield return new ValidationResult("Every class of the break must be named.", [nameof(Occurrences)]);
        }
    }
}

/// <summary>One class of a break, as the participant read it.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class BreakOccurrenceHttpRequest
{
    /// <summary>The class.</summary>
    [NotEmptyIdentifier]
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The start the participant was shown. A class moved since answers 409.</summary>
    public required DateTimeOffset ExpectedStart { get; init; }
}
