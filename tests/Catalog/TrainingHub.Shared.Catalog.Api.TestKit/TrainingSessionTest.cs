using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// Creating a training session and planning its occurrences over HTTP, on both hosts.
/// </summary>
/// <remarks>
/// The rules themselves are the domain's, proven in its own suite, and each stack's orchestration
/// is proven against a database in its unit suite. What only this suite can prove is the whole
/// chain on a real host: the Training Catalog answering whose a training is across the boundary
/// of two contexts, both aggregates committing in one transaction on SQL Server, the calendar's
/// version settling a real race, and the two stacks answering the same contract.
/// <para>
/// It speaks JSON rather than Scheduling's contract types, and that is deliberate: this kit
/// belongs to the Catalog and one bounded context never references another (ADR 0109). A caller
/// of the API holds no contract type either, so what is asserted here is what a client reads.
/// </para>
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class TrainingSessionTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IServiceScopeSource, IHttpClientSource
{
    // A month ahead of whenever the suite runs, so the occurrence is never in the past, and at
    // hours of the day the clocks never skip or repeat in Brussels.
    private static readonly DateOnly Day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);

    /// <summary>
    /// A session is created as a draft, answers its address, and is read back with the
    /// occurrences planned in it, the earliest first.
    /// </summary>
    [Fact]
    public async Task ASession_IsCreatedAsADraft_AndReadBackWithItsOccurrencesInOrder()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await ATrainingOfAsync(trainer);

        var created = await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId });

        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var sessionId = await created.Content.ReadFromJsonAsync<Guid>();
        created.Headers.Location!.AbsolutePath.Should().Be($"/TrainingSession/{sessionId}");

        var afternoon = await PlanAsync(trainer, sessionId, "13:00:00", "16:00:00");
        afternoon.StatusCode.Should().Be(HttpStatusCode.Created);
        afternoon.Headers.Location!.AbsolutePath.Should().Be($"/TrainingSession/{sessionId}",
            "an occurrence is read with its session and has no address of its own");
        var afternoonId = await afternoon.Content.ReadFromJsonAsync<Guid>();

        var morning = await PlanAsync(trainer, sessionId, "09:00:00", "12:00:00");
        morning.StatusCode.Should().Be(HttpStatusCode.Created);
        var morningId = await morning.Content.ReadFromJsonAsync<Guid>();

        var session = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}");

        session.GetProperty("id").GetGuid().Should().Be(sessionId);
        session.GetProperty("trainingId").GetGuid().Should().Be(trainingId);
        session.GetProperty("status").GetString().Should().Be("Draft");

        var occurrences = session.GetProperty("occurrences").EnumerateArray().ToList();
        occurrences.Select(occurrence => occurrence.GetProperty("id").GetGuid())
            .Should().Equal(morningId, afternoonId);

        // Asked for in Brussels local time, answered as instants: the three hours survive the
        // conversion, and so does the day.
        var startsAt = occurrences[0].GetProperty("startsAt").GetDateTimeOffset();
        var endsAt = occurrences[0].GetProperty("endsAt").GetDateTimeOffset();
        (endsAt - startsAt).Should().Be(TimeSpan.FromHours(3));
        startsAt.UtcDateTime.Should().BeOneOf(
            Day.ToDateTime(new TimeOnly(8, 0), DateTimeKind.Utc),
            Day.ToDateTime(new TimeOnly(7, 0), DateTimeKind.Utc));
    }

    /// <summary>
    /// A training that is somebody else's starts no session, and answers what an unknown one does.
    /// </summary>
    [Fact]
    public async Task ASession_ForSomebodyElsesTraining_OrForNone_IsRefused()
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await ATrainingOfAsync(owner);
        var stranger = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var forSomebodyElses = await stranger.PostAsJsonAsync("/TrainingSession", new { trainingId });
        var forNone = await stranger.PostAsJsonAsync("/TrainingSession", new { trainingId = Guid.NewGuid() });

        await ShouldBeRefusedWithAsync(forSomebodyElses, HttpStatusCode.BadRequest, "NotFound");
        await ShouldBeRefusedWithAsync(forNone, HttpStatusCode.BadRequest, "NotFound");
    }

    /// <summary>
    /// The contract refuses a creation that names no training, before any use case runs.
    /// </summary>
    [Fact]
    public async Task ASession_NamingNoTraining_IsRefusedByTheContract()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId = Guid.Empty });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errors").EnumerateObject().Select(error => error.Name)
            .Should().Contain(name => name.Equals("trainingId", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A session that is somebody else's is not found, whether it is read or planned in.
    /// </summary>
    [Fact]
    public async Task SomebodyElsesSession_IsNotFound()
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(owner);
        var stranger = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var read = await stranger.GetAsync($"/TrainingSession/{sessionId}");
        var planned = await PlanAsync(stranger, sessionId, "09:00:00", "12:00:00");

        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
        planned.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var session = await owner.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}");
        session.GetProperty("occurrences").GetArrayLength().Should().Be(0);
    }

    /// <summary>
    /// The rule one session cannot see: a trainer is never in two occurrences at once, even of
    /// two different sessions. The refusal is a conflict, and it carries the calendar's code.
    /// </summary>
    [Fact]
    public async Task AnOccurrence_WhileTheTrainerIsTakenByAnotherSession_IsAConflict()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var first = await ASessionOfAsync(trainer);
        var second = await ASessionOfAsync(trainer, "A second training");
        (await PlanAsync(trainer, first, "09:00:00", "12:00:00")).StatusCode.Should().Be(HttpStatusCode.Created);

        var overlapping = await PlanAsync(trainer, second, "11:00:00", "14:00:00");

        await ShouldBeRefusedWithAsync(overlapping, HttpStatusCode.Conflict, "TrainerCalendar.Overlap");
        var session = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{second}");
        session.GetProperty("occurrences").GetArrayLength().Should().Be(0,
            "the session and the calendar are written together or not at all");
    }

    /// <summary>
    /// Two requests take the same slot of one trainer at the same instant, through two sessions
    /// so that neither meets the other on a session: exactly one wins.
    /// </summary>
    /// <remarks>
    /// Whichever way the race falls — the loser reads the winner's commitment, loses on the
    /// calendar's version, or finds the trainer's first calendar already opened — it answers a
    /// conflict, and the trainer ends up committed once.
    /// </remarks>
    [Fact]
    public async Task TwoOccurrences_TakingTheSameSlotAtOnce_LetExactlyOneThrough()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var first = await ASessionOfAsync(trainer);
        var second = await ASessionOfAsync(trainer, "A second training");

        var responses = await Task.WhenAll(
            PlanAsync(trainer, first, "09:00:00", "12:00:00"),
            PlanAsync(trainer, second, "09:00:00", "12:00:00"));

        responses.Select(response => response.StatusCode).Should().BeEquivalentTo(
            [HttpStatusCode.Created, HttpStatusCode.Conflict]);

        var planned = 0;
        foreach (var sessionId in (Guid[])[first, second])
        {
            var session = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}");
            planned += session.GetProperty("occurrences").GetArrayLength();
        }

        planned.Should().Be(1);
    }

    /// <summary>
    /// What the session itself refuses leaves as a 400 carrying the session's own code.
    /// </summary>
    [Fact]
    public async Task AnOccurrence_TheSessionRefuses_IsABadRequestCarryingItsCode()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer);

        var endingBeforeItStarts = await PlanAsync(trainer, sessionId, "12:00:00", "09:00:00");
        var inThePast = await trainer.PostAsJsonAsync(
            $"/TrainingSession/{sessionId}/occurrences",
            new { day = "2020-01-15", startsAt = "09:00:00", endsAt = "12:00:00" });

        await ShouldBeRefusedWithAsync(
            endingBeforeItStarts, HttpStatusCode.BadRequest, "TrainingSession.OccurrenceEndsBeforeItStarts");
        await ShouldBeRefusedWithAsync(inThePast, HttpStatusCode.BadRequest, "TrainingSession.OccurrenceInThePast");
    }

    /// <summary>
    /// The contract refuses an occurrence with no day or no time, rather than reading a default.
    /// </summary>
    [Fact]
    public async Task AnOccurrence_MissingItsDayOrATime_IsRefusedByTheContract()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer);

        var response = await trainer.PostAsJsonAsync(
            $"/TrainingSession/{sessionId}/occurrences", new { startsAt = "09:00:00" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errors").EnumerateObject().Select(error => error.Name)
            .Should().Contain(["Day", "EndsAt"]);
    }

    private static async Task<Guid> ATrainingOfAsync(HttpClient trainer, string title = "A training to plan")
    {
        var created = await trainer.PostAsJsonAsync("/Training", TrainingRequests.Valid(title));
        created.StatusCode.Should().Be(HttpStatusCode.Created);

        return await created.Content.ReadFromJsonAsync<Guid>();
    }

    private static async Task<Guid> ASessionOfAsync(HttpClient trainer, string title = "A training to plan")
    {
        var trainingId = await ATrainingOfAsync(trainer, title);
        var created = await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId });
        created.StatusCode.Should().Be(HttpStatusCode.Created);

        return await created.Content.ReadFromJsonAsync<Guid>();
    }

    private static Task<HttpResponseMessage> PlanAsync(HttpClient trainer, Guid sessionId, string startsAt, string endsAt)
        => trainer.PostAsJsonAsync(
            $"/TrainingSession/{sessionId}/occurrences",
            new { day = Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), startsAt, endsAt });

    private static async Task ShouldBeRefusedWithAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        response.StatusCode.Should().Be(status);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("domainErrors").EnumerateArray()
            .Select(error => error.GetProperty("errorCode").GetString())
            .Should().Contain(errorCode);
    }
}
