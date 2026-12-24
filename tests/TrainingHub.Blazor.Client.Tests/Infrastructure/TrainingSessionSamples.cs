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

    /// <summary>
    /// A published session of the trainer's own that nobody ever enrolled in, with a participant of
    /// another session expected at its first day (ENR-83).
    /// </summary>
    /// <param name="trainingId">The training it delivers.</param>
    /// <param name="remote">Whether the guest follows that day remotely.</param>
    public static TrainingSessionHttpResponse WithAGuest(Guid trainingId, bool remote = false)
    {
        var session = Upcoming(trainingId);
        var visited = session.Occurrences.First();
        visited.OnsiteSeatsTaken = remote ? 0 : 1;
        visited.RemoteSeatsTaken = remote ? 1 : 0;

        return session;
    }

    /// <summary>A published session nobody joined, its first day moved from place to place (SES-29).</summary>
    /// <param name="trainingId">The training it delivers.</param>
    /// <param name="streets">Where that day was moved to, the oldest move first.</param>
    public static TrainingSessionHttpResponse WithAMovedDay(Guid trainingId, params string[] streets)
    {
        var session = Upcoming(trainingId);
        var moves = session.Occurrences.First().VenueChanges;
        var held = session.Delivery!.Place!.Street;
        foreach (var street in streets)
        {
            moves.Add(new VenueChangeHttpResponse { PreviousVenue = At(held), NewVenue = At(street), Reason = "Burst pipe.", ChangedAt = StartsAt.AddDays(-2) });
            held = street;
        }

        return session;

        static OccurrenceVenueHttpResponse At(string street) => new()
        {
            Place = new TrainingSessionPlaceHttpResponse { Street = street, PostalCode = "1000", City = "Brussels" },
            OnsiteCapacity = 12
        };
    }

    /// <summary>
    /// A published session nobody joined that a replacement holds (SES-35), its first day out of its
    /// trainer's hands: a colleague teaches it, or it still needs a trainer or a new date.
    /// </summary>
    /// <param name="trainingId">The training it delivers.</param>
    /// <param name="postponed">Whether that day awaits a new date instead of a trainer.</param>
    public static TrainingSessionHttpResponse HeldByAReplacement(Guid trainingId, bool postponed = false)
    {
        var session = Upcoming(trainingId);
        session.HeldByAReplacement = true;
        var day = session.Occurrences.First();
        day.AssignedToOwner = false;
        day.Postponed = postponed;

        return session;
    }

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

    /// <summary>
    /// A published session nobody joined, whose two days are always ahead: what a trainer may still do
    /// depends on the clock the screen reads.
    /// </summary>
    /// <param name="trainingId">The training it delivers.</param>
    public static TrainingSessionHttpResponse Upcoming(Guid trainingId)
    {
        var session = Published(trainingId);
        var start = DateTimeOffset.UtcNow.AddDays(5);
        foreach (var day in session.Occurrences)
        {
            day.StartsAt = start;
            day.EndsAt = start.AddHours(3);
            start = start.AddDays(1);
        }

        return session;
    }

    private static TrainingOccurrenceHttpResponse Occurrence(DateTimeOffset startsAt, int seatsTaken = 0) => new()
    {
        Id = Guid.CreateVersion7(),
        StartsAt = startsAt,
        EndsAt = startsAt.AddHours(3),
        AssignedToOwner = true,
        OnsiteSeatsTaken = seatsTaken
    };
}
