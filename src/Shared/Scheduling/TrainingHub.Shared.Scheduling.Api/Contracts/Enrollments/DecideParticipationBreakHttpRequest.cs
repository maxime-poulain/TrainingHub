using System.Text.Json.Serialization;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>
/// The body of <c>POST /TrainingSession/{trainingSessionId}/enrollments/{enrollmentId}/participation-break/decision</c>.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class DecideParticipationBreakHttpRequest
{
    /// <summary>Whether the trainer approves the break. False refuses it.</summary>
    public required bool Approved { get; init; }

    /// <summary>The <c>requestedAt</c> of the request the trainer read, so a newer one is never answered in its place.</summary>
    public required DateTimeOffset RequestedAt { get; init; }
}
