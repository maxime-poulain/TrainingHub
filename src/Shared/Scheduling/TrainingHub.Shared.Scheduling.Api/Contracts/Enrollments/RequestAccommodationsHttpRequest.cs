using System.Text.Json.Serialization;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>The body of <c>PUT /Enrollment/{enrollmentId}/accommodations</c>.</summary>
/// <remarks>
/// Names from a closed list and a consent. There is no room for an explanation or a diagnosis, and
/// a body that adds one is refused rather than ignored.
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RequestAccommodationsHttpRequest
{
    /// <summary>
    /// What to arrange, at least one of <c>StepFreeAccess</c>, <c>AdaptedSeating</c>,
    /// <c>CaptionsOrWrittenSupport</c>, <c>LargePrint</c> and <c>ExtraBreaks</c>.
    /// </summary>
    public required List<string> Needs { get; init; }

    /// <summary>
    /// Whether the participant agrees that the responsible trainer, a replacement for their own
    /// classes and the administration read these needs until the enrollment or the session ends.
    /// </summary>
    public required bool Consent { get; init; }
}
