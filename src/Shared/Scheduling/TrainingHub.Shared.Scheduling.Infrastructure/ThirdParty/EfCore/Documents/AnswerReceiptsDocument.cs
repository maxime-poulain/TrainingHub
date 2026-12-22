using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>Receipts</c> column: the enrollments that answered a survey, as a JSON list of identifiers.
/// </summary>
/// <remarks>
/// Identifiers alone. An instant, a rank or a rating beside one of them would help match an answer to
/// its author (ADR 0204).
/// </remarks>
internal static class AnswerReceiptsDocument
{
    private const string Column = "Receipts";

    /// <summary>
    /// Writes the receipts as the document their column holds.
    /// </summary>
    public static string Write(AnswerReceipts receipts)
        => StoredDocument.Write(receipts.Enrollments.Select(enrollment => enrollment.Value).ToList());

    /// <summary>
    /// Rebuilds the receipts from the document their column holds.
    /// </summary>
    public static AnswerReceipts Read(string json)
        => StoredValue.Read(
            AnswerReceipts.Create(StoredDocument.Read<List<Guid>>(json, Column).ConvertAll(EnrollmentId.Create)), Column);
}
