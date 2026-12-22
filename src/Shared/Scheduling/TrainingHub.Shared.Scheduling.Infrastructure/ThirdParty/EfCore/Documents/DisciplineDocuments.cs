using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>Rebuild the enrollment's decisions through domain factories (ADR 0115).</summary>
internal static class DisciplineDocuments
{
    internal static string WriteReprimands(List<Reprimand> items)
        => StoredDocument.Write(items.ConvertAll(item =>
            new StoredReprimand(item.Severity.Name, item.RecordedBy.Value, item.RecordedAt, item.Justification.Text,
                item.CorrectedBy?.Value, item.CorrectedAt, item.CorrectionReason?.Text)));

    internal static List<Reprimand> ReadReprimands(string json)
        => StoredDocument.Read<List<StoredReprimand>>(json, "Reprimands")
            .ConvertAll(item => StoredValue.Read(Reprimand.Create(
                StoredValue.Read(ReprimandSeverity.Create(item.Severity), "Reprimands"),
                UserId.Create(item.RecordedBy), item.RecordedAt,
                Reason(item.Justification, "Reprimands"), Account(item.CorrectedBy), item.CorrectedAt,
                item.CorrectionReason is null ? null : Reason(item.CorrectionReason, "Reprimands")), "Reprimands"));

    internal static string WriteCorrections(List<CorrectedExclusion> items)
        => StoredDocument.Write(items.ConvertAll(item => new StoredCorrection(item.ExcludedBy.Value,
            item.ExcludedAt, item.Motive.Code, item.Motive.Explanation, item.CorrectedBy.Value, item.CorrectedAt,
            item.Justification.Text, item.Document is null ? null : ToStorage(item.Document))));

    internal static List<CorrectedExclusion> ReadCorrections(string json)
        => StoredDocument.Read<List<StoredCorrection>>(json, "CorrectedExclusions")
            .ConvertAll(item => StoredValue.Read(CorrectedExclusion.Create(
                UserId.Create(item.ExcludedBy), item.ExcludedAt,
                StoredValue.Read(ExclusionMotive.Create(item.Code, item.Explanation), "CorrectedExclusions"),
                UserId.Create(item.CorrectedBy), item.CorrectedAt,
                Reason(item.Justification, "CorrectedExclusions"),
                item.Document is null ? null : FromStorage(item.Document)), "CorrectedExclusions"));

    internal static string WriteDocument(ExclusionDocument document) => StoredDocument.Write(ToStorage(document));

    internal static ExclusionDocument ReadDocument(string json)
        => FromStorage(StoredDocument.Read<StoredHandover>(json, "ExclusionDocument"));

    private static StoredHandover ToStorage(ExclusionDocument document)
        => new(document.MeetingMode.Name, document.DeliveredBy.Value, document.DeliveredAt, document.RefusedBy?.Value,
            document.RefusedAt, document.SignatureMethod?.Name, document.SignatureRecordedBy?.Value, document.SignedAt);

    private static ExclusionDocument FromStorage(StoredHandover item)
        => StoredValue.Read(ExclusionDocument.Create(Step(item.Mode), UserId.Create(item.Author), item.DeliveredAt,
            Account(item.RefusedBy), item.RefusedAt, item.Method is null ? null : Step(item.Method),
            Account(item.SignatureRecordedBy), item.SignedAt), "ExclusionDocument");

    private static HandoverStep Step(string name) => StoredValue.Read(HandoverStep.Create(name), "ExclusionDocument");

    private static DisciplinaryJustification Reason(string text, string column)
        => StoredValue.Read(DisciplinaryJustification.Create(text), column);

    private static UserId? Account(Guid? id) => id.HasValue ? UserId.Create(id.Value) : null;

    private sealed record StoredHandover(string Mode, Guid Author, DateTimeOffset DeliveredAt, Guid? RefusedBy,
        DateTimeOffset? RefusedAt, string? Method, Guid? SignatureRecordedBy, DateTimeOffset? SignedAt);

    private sealed record StoredReprimand(string Severity, Guid RecordedBy, DateTimeOffset RecordedAt,
        string Justification, Guid? CorrectedBy, DateTimeOffset? CorrectedAt, string? CorrectionReason);

    private sealed record StoredCorrection(Guid ExcludedBy, DateTimeOffset ExcludedAt,
        string Code, string? Explanation, Guid CorrectedBy, DateTimeOffset CorrectedAt,
        string Justification, StoredHandover? Document);
}
