using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>AccommodationRequest</c> column: the practical needs a participant agreed to share, and
/// when, written as one JSON document and rebuilt through the domain's factories.
/// </summary>
/// <remarks>
/// One nullable column on the enrollment, so deleting the request empties it in the same statement
/// that ends the enrollment, and no other row can be left holding it (ADR 0202).
/// </remarks>
internal static class AccommodationRequestDocument
{
    private const string Column = "AccommodationRequest";

    /// <summary>
    /// Writes a request as the document its column holds.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The JSON document.</returns>
    public static string Write(AccommodationRequest request)
        => StoredDocument.Write(new StoredRequest([.. request.Needs.Select(need => need.Name)], request.Consent.GivenAt));

    /// <summary>
    /// Rebuilds a request from the document its column holds.
    /// </summary>
    /// <param name="json">The JSON document.</param>
    /// <returns>The request.</returns>
    public static AccommodationRequest Read(string json)
    {
        var stored = StoredDocument.Read<StoredRequest>(json, Column);

        return StoredValue.Read(AccommodationRequest.Create(
            stored.Needs.ConvertAll(name => StoredValue.Read(AccommodationNeed.Create(name), Column)),
            StoredValue.Read(AccommodationConsent.Create(given: true, stored.ConsentedAt), Column)), Column);
    }

    private sealed record StoredRequest(List<string> Needs, DateTimeOffset ConsentedAt);
}
