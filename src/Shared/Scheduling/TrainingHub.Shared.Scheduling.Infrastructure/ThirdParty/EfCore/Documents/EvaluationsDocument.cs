using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

internal static class EvaluationsDocument
{
    private const string Column = "Evaluations";

    public static string Write(List<OccurrenceEvaluation> evaluations)
        => StoredDocument.Write(evaluations.ConvertAll(item => new StoredRevision(
            item.EnrollmentId.Value, item.Score.Value, item.Comment, [.. item.Motives], item.RecordedAt)));

    public static List<OccurrenceEvaluation> Read(string json)
        => StoredDocument.Read<List<StoredRevision>>(json, Column).ConvertAll(item => StoredValue.Read(
            OccurrenceEvaluation.Create(EnrollmentId.Create(item.EnrollmentId),
                StoredValue.Read(EvaluationScore.Create(item.Score), Column), item.Comment, item.Motives, item.RecordedAt), Column));

    private sealed record StoredRevision(Guid EnrollmentId, int Score, string? Comment, string[] Motives, DateTimeOffset RecordedAt);
}
