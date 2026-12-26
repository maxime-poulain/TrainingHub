using System.Diagnostics.CodeAnalysis;
using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;

/// <summary>
/// Names one comment to whoever may read it, the public included.
/// </summary>
/// <remarks>
/// Each subject of an answer has its own, drawn at random. The identifier of the answer would tell a reader that
/// a comment on the trainer and one on the training come from the same person (ADR 0222).
/// </remarks>
public sealed class FeedbackCommentId : EntityId<FeedbackCommentId>
{
    [SuppressMessage("Style", "IDE0051:Remove unused private members",
        Justification = "EntityId<T>.BuildFactory resolves this constructor with GetConstructor(..., NonPublic) and compiles it into the factory every Create and Generate call goes through. It is the only way an identifier is ever built; the analyzer cannot see a call that a compiled expression tree makes.")]
    private FeedbackCommentId(Guid value) : base(value)
    {
    }
}
