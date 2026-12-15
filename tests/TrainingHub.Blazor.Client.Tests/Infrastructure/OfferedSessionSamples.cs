using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Tests.Infrastructure;

/// <summary>
/// An offered session as the API answers it, a month ahead and open for enrollment, for the facts
/// about the offer and the enrollment dialog (ADR 0128).
/// </summary>
internal static class OfferedSessionSamples
{
    /// <summary>A hybrid session in Brussels at 450 euros excluding 21% VAT.</summary>
    /// <param name="onsiteLeft">The seats left on site, or none offered.</param>
    /// <param name="remoteLeft">The seats left remotely, or none offered.</param>
    public static OfferedSessionHttpResponse Hybrid(int? onsiteLeft, int? remoteLeft)
    {
        var startsAt = DateTimeOffset.UtcNow.AddDays(30);

        return new OfferedSessionHttpResponse
        {
            Id = Guid.CreateVersion7(),
            Occurrences = [new SessionOccurrenceHttpResponse { StartsAt = startsAt, EndsAt = startsAt.AddHours(3) }],
            Mode = "Hybrid",
            VenueName = "Residence Palace",
            City = "Brussels",
            Price = new TrainingSessionPriceHttpResponse
            {
                AmountExcludingVat = 450,
                VatRate = 21,
                Vat = 94.5,
                AmountIncludingVat = 544.5
            },
            EnrollmentOpensAt = DateTimeOffset.UtcNow.AddDays(-1),
            EnrollmentClosesAt = DateTimeOffset.UtcNow.AddDays(20),
            OnsiteSeatsLeft = onsiteLeft,
            RemoteSeatsLeft = remoteLeft
        };
    }
}
