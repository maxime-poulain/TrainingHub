using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>Rehydrate the private declarations through their factory.</summary>
internal static class AbsenceReportsDocument
{
    private const string Column = "AbsenceReports";

    public static string Write(List<AbsenceReport> reports)
        => StoredDocument.Write(reports.ConvertAll(report => new StoredReport(report.TrainingOccurrenceId.Value,
            report.ReportedAt, report.JustificationRequested, report.ReviewedBy?.Value, report.ReviewedAt, report.Accepted)));

    public static List<AbsenceReport> Read(string json)
        => StoredDocument.Read<List<StoredReport>>(json, Column).ConvertAll(report => StoredValue.Read(
            AbsenceReport.Create(TrainingOccurrenceId.Create(report.OccurrenceId), report.ReportedAt,
                report.JustificationRequested, report.ReviewedBy is { } id ? UserId.Create(id) : null,
                report.ReviewedAt, report.Accepted), Column));

    private sealed record StoredReport(Guid OccurrenceId, DateTimeOffset ReportedAt, bool JustificationRequested,
        Guid? ReviewedBy, DateTimeOffset? ReviewedAt, bool? Accepted);
}
