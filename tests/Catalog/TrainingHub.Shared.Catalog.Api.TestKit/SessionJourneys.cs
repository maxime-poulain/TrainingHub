using System.Globalization;
using System.Net;
using System.Text.Json;
using AwesomeAssertions;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// The sessions the Scheduling facts of this kit start from, built over HTTP the way a trainer
/// builds them, so that one fact does not copy another's set-up.
/// </summary>
internal static class SessionJourneys
{
    // The first Monday of next February leaves a whole week free of Belgian holidays,
    // even when the suite runs in December and enrollment closes in January.
    internal static DateOnly PlanningDay { get; } = Enumerable.Range(1, 7)
        .Select(day => new DateOnly(DateTime.UtcNow.Year + 1, 2, day))
        .First(day => day.DayOfWeek == DayOfWeek.Monday);

    // Each session delivers a training of its own, titled apart: one trainer cannot hold two
    // trainings of the same title.
    internal static async Task<Guid> ASessionOfAsync(HttpClient trainer, string title)
    {
        var training = await trainer.PostAsJsonAsync("/Training", TrainingRequests.Valid(title));
        training.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await trainer.PostAsJsonAsync(
            "/TrainingSession", new { trainingId = await training.Content.ReadFromJsonAsync<Guid>() });
        created.StatusCode.Should().Be(HttpStatusCode.Created);

        return await created.Content.ReadFromJsonAsync<Guid>();
    }

    // A hybrid session next February, open for enrollment since yesterday, published.
    internal static Task<Guid> APublishedSessionOfAsync(HttpClient trainer, int onsiteCapacity = 12)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        return APublishedSessionOfAsync(trainer, "A training to enroll in", new SessionPlan(
            Day: PlanningDay, StartsAt: "09:00:00", EndsAt: "12:00:00",
            OpensOn: today.AddDays(-1), OpensAt: "09:00:00",
            ClosesOn: today.AddDays(20), ClosesAt: "18:00:00",
            MinimumParticipants: 2), onsiteCapacity);
    }

    // Optionally repeat the same slot in the following weeks for a session that can end between occurrences.
    internal static async Task<Guid> APublishedSessionOfAsync(
        HttpClient trainer, string title, SessionPlan plan, int onsiteCapacity = 12, int weeklyRepeats = 0,
        string street = "Rue de la Loi 16")
    {
        var sessionId = await ASessionOfAsync(trainer, title);
        return await PublishSessionAsync(trainer, sessionId, plan, onsiteCapacity, weeklyRepeats, street);
    }

    internal static async Task<Guid> PublishSessionAsync(
        HttpClient trainer, Guid sessionId, SessionPlan plan, int onsiteCapacity, int weeklyRepeats = 0, string street = "Rue de la Loi 16")
    {
        var url = $"/TrainingSession/{sessionId}";
        (await trainer.PostAsJsonAsync($"{url}/occurrences", new
        {
            day = Iso(plan.Day),
            startsAt = plan.StartsAt,
            endsAt = plan.EndsAt
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        for (var week = 1; week <= weeklyRepeats; week++)
        {
            (await trainer.PostAsJsonAsync($"{url}/occurrences", new
            {
                day = Iso(plan.Day.AddDays(7 * week)),
                startsAt = plan.StartsAt,
                endsAt = plan.EndsAt
            })).StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var version = await trainer.GetETagAsync(url);
        foreach (var (part, body) in new (string, object)[]
                 {
                     ("delivery", new
                     {
                         mode = "Hybrid",
                         place = new { street, postalCode = "1000", city = "Brussels" },
                         onsiteCapacity,
                         remoteRoom = new { url = "https://meet.example.com/enrollment" }
                     }),
                     ("minimum-participants", new { minimumParticipants = plan.MinimumParticipants }),
                     ("price", new { amountExcludingVat = plan.AmountExcludingVat, vatRate = 21 }),
                     ("enrollment-period", new
                     {
                         opensOn = Iso(plan.OpensOn),
                         opensAt = plan.OpensAt,
                         closesOn = Iso(plan.ClosesOn),
                         closesAt = plan.ClosesAt
                     })
                 })
        {
            var described = await trainer.PutWithIfMatchAsync($"{url}/{part}", body, version);
            described.StatusCode.Should().Be(HttpStatusCode.OK);
            version = described.Headers.ETag!.ToString();
        }

        (await trainer.PostAsync($"{url}/publish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        return sessionId;
    }

    // What a member sends back to declare that they meet the prerequisites they just read (ADR 0203).
    // Whoever may not read them, or finds no published session, has nothing to send.
    internal static async Task<string?> ReadPrerequisitesAsync(HttpClient member, Guid sessionId)
    {
        var response = await member.GetAsync($"/Enrollment/prerequisites/{sessionId}");
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var stated = await response.Content.ReadFromJsonAsync<JsonElement>();
        return stated.TryGetProperty("reference", out var reference) ? reference.GetString() : null;
    }

    // Enrolls the way the screen does: reads the prerequisites, then declares them.
    internal static async Task<HttpResponseMessage> EnrollAsync(HttpClient member, Guid trainingSessionId, string seat)
        => await member.PostAsJsonAsync("/Enrollment", new
        {
            trainingSessionId,
            seat,
            prerequisitesReference = await ReadPrerequisitesAsync(member, trainingSessionId)
        });

    /// <summary>A day as the API reads it.</summary>
    /// <param name="day">The day.</param>
    /// <returns>The day, as <c>yyyy-MM-dd</c>.</returns>
    internal static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>
/// The one day of a session, when it can be enrolled in and how many it needs, in Brussels time as
/// the API reads them.
/// </summary>
/// <param name="Day">The day of the occurrence.</param>
/// <param name="StartsAt">When it starts, as <c>HH:mm:ss</c>.</param>
/// <param name="EndsAt">When it ends, as <c>HH:mm:ss</c>.</param>
/// <param name="OpensOn">The day enrollment opens.</param>
/// <param name="OpensAt">The time enrollment opens.</param>
/// <param name="ClosesOn">The day enrollment closes.</param>
/// <param name="ClosesAt">The time enrollment closes.</param>
/// <param name="MinimumParticipants">The fewest participants the session needs.</param>
/// <param name="AmountExcludingVat">What a seat costs, in euros excluding VAT. Zero is a free session.</param>
internal sealed record SessionPlan(
    DateOnly Day,
    string StartsAt,
    string EndsAt,
    DateOnly OpensOn,
    string OpensAt,
    DateOnly ClosesOn,
    string ClosesAt,
    int MinimumParticipants,
    decimal AmountExcludingVat = 450m);
