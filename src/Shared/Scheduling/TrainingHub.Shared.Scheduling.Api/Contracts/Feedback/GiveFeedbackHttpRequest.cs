namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>
/// The body of <c>PUT /Enrollment/{enrollmentId}/feedback</c>: a review of the trainer and one of the training, both
/// required.
/// </summary>
public sealed class GiveFeedbackHttpRequest
{
    /// <summary>What the participant says of the trainer.</summary>
    public required SubjectReviewHttpRequest Trainer { get; init; }

    /// <summary>What the participant says of the training, against its description, prerequisites and topics.</summary>
    public required SubjectReviewHttpRequest Training { get; init; }
}
