using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;

/// <summary>
/// The enrollments that have answered a survey, each one once, without anything about their answers.
/// </summary>
/// <remarks>
/// Always sorted by identifier, because the order of arrival would say who answered last (ADR 0204).
/// </remarks>
public sealed class AnswerReceipts : ValueObject
{
    /// <summary>The enrollments, by identifier.</summary>
    public IReadOnlyList<EnrollmentId> Enrollments { get; }

    /// <summary>The receipts of a survey nobody has answered.</summary>
    public static readonly AnswerReceipts None = new([]);

    private AnswerReceipts(IReadOnlyCollection<EnrollmentId> enrollments)
        => Enrollments = [.. enrollments.OrderBy(enrollment => enrollment.Value)];

    /// <summary>Gathers receipts, provided no enrollment has two.</summary>
    /// <param name="enrollments">The enrollments that answered, in any order.</param>
    /// <returns>The receipts, or a refusal when an enrollment appears twice.</returns>
    public static Result<AnswerReceipts> Create(IReadOnlyCollection<EnrollmentId> enrollments)
    {
        ArgumentNullException.ThrowIfNull(enrollments);

        return enrollments.Distinct().Count() == enrollments.Count
            ? Result<AnswerReceipts>.Success(new AnswerReceipts(enrollments))
            : Result<AnswerReceipts>.Failure(FeedbackSurveyErrorCodes.AlreadyAnswered,
                "You have already answered, and an answer cannot be changed.");
    }

    /// <summary>Whether an enrollment has answered.</summary>
    public bool Include(EnrollmentId enrollmentId) => Enrollments.Contains(enrollmentId);

    /// <summary>Adds the receipt of one more enrollment, provided it has none yet.</summary>
    public Result<AnswerReceipts> With(EnrollmentId enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(enrollmentId);
        return Create([.. Enrollments, enrollmentId]);
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents() => Enrollments;
}
