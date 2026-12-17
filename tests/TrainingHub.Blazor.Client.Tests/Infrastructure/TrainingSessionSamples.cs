using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Tests.Infrastructure;

/// <summary>
/// A trainer's session as the API answers it, for the facts about the session screens.
/// </summary>
internal static class TrainingSessionSamples
{
    /// <summary>The first day the samples are delivered on: 15 March 2027, 09:00 to 12:00 in Brussels.</summary>
    public static readonly DateTimeOffset StartsAt = new(2027, 3, 15, 8, 0, 0, TimeSpan.Zero);

    /// <summary>A draft with one day planned and nothing else said.</summary>
    /// <param name="trainingId">The training it delivers.</param>
    public static TrainingSessionHttpResponse Draft(Guid trainingId) => new()
    {
        Id = Guid.CreateVersion7(),
        TrainingId = trainingId,
        Status = "Draft",
        Occurrences = [Occurrence(StartsAt)]
    };

    /// <summary>A published hybrid session, with seats taken as given on each of its two days.</summary>
    /// <param name="trainingId">The training it delivers.</param>
    /// <param name="seatsTaken">The seats taken on site, by enrollment and on each day.</param>
    public static TrainingSessionHttpResponse Published(Guid trainingId, int seatsTaken = 0) => new()
    {
        Id = Guid.CreateVersion7(),
        TrainingId = trainingId,
        Status = "Published",
        Occurrences = [Occurrence(StartsAt, seatsTaken), Occurrence(StartsAt.AddDays(1), seatsTaken)],
        Delivery = new TrainingSessionDeliveryHttpResponse
        {
            Mode = "Hybrid",
            Place = new TrainingSessionPlaceHttpResponse { Street = "Rue de la Loi 16", PostalCode = "1000", City = "Brussels" },
            OnsiteCapacity = 12,
            RemoteRoom = new TrainingSessionRemoteRoomHttpResponse { Url = "https://meet.example.com/session" }
        },
        EnrollmentOpensAt = StartsAt.AddDays(-30),
        EnrollmentClosesAt = StartsAt.AddDays(-5),
        MinimumParticipants = 4,
        Price = new TrainingSessionPriceHttpResponse { AmountExcludingVat = 450, VatRate = 21, Vat = 94.5, AmountIncludingVat = 544.5 },
        OnsiteSeatsTaken = seatsTaken,
        EnrollmentHasBegun = seatsTaken > 0
    };

    /// <summary>The read of a session, with the version an edit sends back.</summary>
    /// <param name="session">The session.</param>
    /// <param name="version">The version, as the ETag carries it.</param>
    public static SwaggerResponse<TrainingSessionHttpResponse> Read(TrainingSessionHttpResponse session, string version = "\"v1\"") =>
        new(200, new Dictionary<string, IEnumerable<string>> { ["ETag"] = [version] }, session);

    /// <summary>The read of a training, for the title the screens show.</summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="title">Its title.</param>
    public static SwaggerResponse<TrainingHttpResponse> Training(Guid trainingId, string title) =>
        new(200, new Dictionary<string, IEnumerable<string>>(), new TrainingHttpResponse
        {
            Id = trainingId,
            Title = title,
            TrainerId = Guid.NewGuid(),
            Topics = [],
            Description = "A sentence long enough to describe it.",
            Prerequisites = "A sentence long enough to describe it.",
            AcquiredSkills = "A sentence long enough to describe it."
        });

    private static TrainingOccurrenceHttpResponse Occurrence(DateTimeOffset startsAt, int seatsTaken = 0) => new()
    {
        Id = Guid.CreateVersion7(),
        StartsAt = startsAt,
        EndsAt = startsAt.AddHours(3),
        OnsiteSeatsTaken = seatsTaken
    };
}
