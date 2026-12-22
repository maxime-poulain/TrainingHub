using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>Keep the requests and the marks on the same versioned row.</summary>
internal static class ReviewsDocument
{
    private const string Column = "Reviews";

    public static string Write(List<AttendanceReview> reviews)
        => StoredDocument.Write(reviews.ConvertAll(item => new StoredReview(item.EnrollmentId.Value,
            item.Participant.Value, item.Original.Name, item.Requested.Name, item.RequestedAt, item.Appeal,
            item.ReviewedBy?.Value, item.ReviewedAt, item.Accepted)));

    public static List<AttendanceReview> Read(string json)
        => StoredDocument.Read<List<StoredReview>>(json, Column).ConvertAll(item => StoredValue.Read(
            AttendanceReview.Create(EnrollmentId.Create(item.EnrollmentId), UserId.Create(item.Participant),
                StoredValue.Read(AttendanceMark.Parse(item.Original), Column),
                StoredValue.Read(AttendanceMark.Take(item.Requested), Column),
                item.RequestedAt, item.Appeal, item.ReviewedBy is { } id ? UserId.Create(id) : null,
                item.ReviewedAt, item.Accepted), Column));

    private sealed record StoredReview(Guid EnrollmentId, Guid Participant, string Original, string Requested,
        DateTimeOffset RequestedAt, bool Appeal, Guid? ReviewedBy, DateTimeOffset? ReviewedAt, bool? Accepted);
}
