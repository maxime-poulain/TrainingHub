using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Xunit;
using static TrainingHub.Shared.Catalog.Api.TestKit.SessionJourneys;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// A trainer's private calendar, the reservations it protects and the conflicts only that trainer
/// can resolve. Both hosts exercise the same HTTP contract against SQL Server.
/// </summary>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class TrainerCalendarTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IServiceScopeSource, IHttpClientSource, IClockSource
{
    /// <summary>Both hosts preserve the owner and transfer the duty only after the invited colleague agrees.</summary>
    [Fact]
    public async Task Replacement_RequiresTheColleaguesConsentAndKeepsTheSessionPrivate()
    {
        const string duties = "/TrainerReplacement";
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var colleague = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var candidateId = (await colleague.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        var trainingSessionId = await APublishedSessionOfAsync(owner);
        var occurrence = (await owner.GetFromJsonAsync<JsonElement>(duties)).GetProperty("items")[0].GetProperty("slots")[0];
        var occurrenceIds = new[] { occurrence.GetProperty("occurrenceId").GetGuid() };

        (await owner.PostAsJsonAsync(duties + "/propose", new { trainingSessionId, candidateId, occurrenceIds }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await owner.PostAsJsonAsync(duties + "/propose", new { trainingSessionId, candidateId, occurrenceIds, qualificationConfirmed = true }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var invited = (await colleague.GetFromJsonAsync<JsonElement>(duties)).GetProperty("items")[0].GetProperty("slots")[0];
        invited.GetProperty("assignedTrainerId").GetGuid().Should().NotBe(candidateId);
        var answer = new { trainingSessionId, invitationId = invited.GetProperty("invitationId").GetGuid(), accept = true };
        (await owner.PostAsJsonAsync(duties + "/answer", answer)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await colleague.PostAsJsonAsync(duties + "/answer", answer)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var assigned = (await owner.GetFromJsonAsync<JsonElement>(duties)).GetProperty("items")[0].GetProperty("slots")[0];
        assigned.GetProperty("assignedTrainerId").GetGuid().Should().Be(candidateId);
        (await colleague.GetAsync($"/TrainingSession/{trainingSessionId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await owner.GetAsync($"/TrainingSession/{trainingSessionId}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private const string Calendar = "/TrainerCalendar";
    private const string Periods = Calendar + "/unavailabilities";

    // A Tuesday clear of Belgian holidays, independently of when the test runs.
    private static readonly DateOnly Day = FirstTuesdayOfFebruary(DateTime.UtcNow.Year + 1);

    /// <summary>A calendar can begin with a private period, before the trainer offers anything.</summary>
    [Fact]
    public async Task BeforeTheFirstOccurrence_OnlyTheOwnerSeesThePeriod_AndItsVersionGuardsEveryEdit()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var other = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var empty = await trainer.GetETagAsync(Calendar);

        (await trainer.PostAsJsonAsync(Periods, Period(Day))).StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);
        var created = await DeclareAsync(trainer, empty);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = await created.Content.ReadFromJsonAsync<Guid>();
        var resource = $"{Periods}/{id}";
        var version = await trainer.GetETagAsync(Calendar);
        version.Should().NotBe(empty);

        var anotherCalendar = await other.GetFromJsonAsync<JsonElement>(Calendar);
        anotherCalendar.GetProperty("unavailabilities").GetArrayLength().Should().Be(0);
        (await trainer.PutWithIfMatchAsync(resource, Period(Day.AddDays(1)), empty))
            .StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await trainer.PutWithIfMatchAsync(resource, Period(Day.AddDays(1)), version))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await DeleteAsync(trainer, resource, version)).StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await DeleteAsync(trainer, resource, await trainer.GetETagAsync(Calendar)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var cleared = await trainer.GetFromJsonAsync<JsonElement>(Calendar);
        cleared.GetProperty("unavailabilities").GetArrayLength().Should().Be(0);
    }

    /// <summary>A declaration leaves an existing occurrence in place until the trainer moves it.</summary>
    [Fact]
    public async Task DeclaringUnavailability_FlagsTheExistingOccurrenceAndBlocksNewReservations()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var session = await ASessionOfAsync(trainer, "An existing commitment");
        var url = $"/TrainingSession/{session}";
        var created = await PlanAsync(trainer, session, "09:00:00", "12:00:00");
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var occurrence = await created.Content.ReadFromJsonAsync<Guid>();
        var version = await trainer.GetETagAsync(url);

        (await DeclareAsync(trainer, await trainer.GetETagAsync(Calendar))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await trainer.GetETagAsync(url)).Should().Be(version);
        var blocked = await trainer.GetFromJsonAsync<JsonElement>(Calendar);
        var conflict = blocked.GetProperty("occurrencesToReschedule").EnumerateArray().Single();
        conflict.GetProperty("trainingOccurrenceId").GetGuid().Should().Be(occurrence);
        conflict.GetProperty("trainingSessionId").GetGuid().Should().Be(session);
        (await PlanAsync(trainer, session, "13:00:00", "14:00:00")).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var move = new { day = Iso(Day.AddDays(1)), startsAt = "09:00:00", endsAt = "12:00:00" };
        (await trainer.PutWithIfMatchAsync($"{url}/occurrences/{occurrence}", move, version))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var resolved = await trainer.GetFromJsonAsync<JsonElement>(Calendar);
        resolved.GetProperty("occurrencesToReschedule").GetArrayLength().Should().Be(0);
        resolved.GetProperty("unavailabilities").GetArrayLength().Should().Be(1);
    }

    /// <summary>Two sessions in different places require a full hour of travel time.</summary>
    [Fact]
    public async Task ASecondLocation_RequiresSixtyMinutes_AndARefusalReservesNothing()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var first = await ASessionOfAsync(trainer, "The morning class");
        var second = await ASessionOfAsync(trainer, "The afternoon class");
        await DescribeAsync(trainer, first, "1000", "Brussels");
        await DescribeAsync(trainer, second, "4000", "Liege");
        (await PlanAsync(trainer, first, "09:00:00", "12:00:00")).StatusCode.Should().Be(HttpStatusCode.Created);

        (await PlanAsync(trainer, second, "12:59:00", "14:00:00")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await PlanAsync(trainer, second, "13:00:00", "14:00:00")).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static DateOnly FirstTuesdayOfFebruary(int year)
    {
        var first = new DateOnly(year, 2, 1);
        return first.AddDays((7 + (int)DayOfWeek.Tuesday - (int)first.DayOfWeek) % 7);
    }

    private static object Period(DateOnly day)
        => new { startDay = Iso(day), startsAt = "08:00:00", endDay = Iso(day), endsAt = "17:00:00" };

    private static Task<HttpResponseMessage> DeclareAsync(HttpClient trainer, string version)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Periods) { Content = JsonContent.Create(Period(Day)) };
        request.Headers.TryAddWithoutValidation("If-Match", version);
        return trainer.SendAsync(request);
    }

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient trainer, string url, string version)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, url);
        request.Headers.TryAddWithoutValidation("If-Match", version);
        return trainer.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PlanAsync(HttpClient trainer, Guid session, string startsAt, string endsAt)
        => trainer.PostAsJsonAsync($"/TrainingSession/{session}/occurrences", new { day = Iso(Day), startsAt, endsAt });

    private static async Task DescribeAsync(HttpClient trainer, Guid session, string postalCode, string city)
    {
        var url = $"/TrainingSession/{session}";
        var delivery = new { mode = "Onsite", place = new { street = "Main Street 1", postalCode, city }, onsiteCapacity = 12 };
        (await trainer.PutWithIfMatchAsync($"{url}/delivery", delivery, await trainer.GetETagAsync(url)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
