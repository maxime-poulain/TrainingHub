using System.Text.Json.Serialization;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>The body of <c>POST /Enrollment/{enrollmentId}/occurrences/{trainingOccurrenceId}/decline</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class DeclineOccurrenceHttpRequest
{
    /// <summary>The new start the participant was shown when they declined it.</summary>
    public required DateTimeOffset ExpectedStart { get; init; }
}
