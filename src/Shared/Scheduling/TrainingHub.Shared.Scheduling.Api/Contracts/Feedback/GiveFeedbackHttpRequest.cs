using System.Text.Json.Serialization;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>The body of <c>POST /Enrollment/{enrollmentId}/feedback</c>: four ratings from 1 to 5, all of them required.</summary>
/// <remarks>Any other member is refused, so no text can travel with an anonymous answer (ADR 0204).</remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class GiveFeedbackHttpRequest
{
    /// <summary>What was taught.</summary>
    public required int Content { get; init; }

    /// <summary>How the trainer taught it.</summary>
    public required int Trainer { get; init; }

    /// <summary>How the session was organized.</summary>
    public required int Organization { get; init; }

    /// <summary>How willingly the participant would recommend it.</summary>
    public required int Recommendation { get; init; }
}
