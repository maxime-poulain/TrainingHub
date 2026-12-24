using System.Globalization;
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
    where TFactory : IResettableDatabase, IServiceScopeSource, IHttpClientSource, IClockSource, IMailboxSource
{
    /// <summary>Both hosts preserve the owner and transfer the duty only after the invited colleague agrees.</summary>
    [Fact]
    public async Task Replacement_RequiresTheColleaguesConsentAndKeepsTheSessionPrivate()
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var colleague = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var candidateId = (await colleague.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        var trainingSessionId = await APublishedSessionOfAsync(owner);
        var occurrence = (await owner.GetFromJsonAsync<JsonElement>(Duties)).GetProperty("items")[0].GetProperty("slots")[0];
        var occurrenceIds = new[] { occurrence.GetProperty("occurrenceId").GetGuid() };

        (await owner.PostAsJsonAsync(Duties + "/propose", new { trainingSessionId, candidateId, occurrenceIds }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await owner.PostAsJsonAsync(Duties + "/propose", new { trainingSessionId, candidateId, occurrenceIds, qualificationConfirmed = true }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var invited = (await colleague.GetFromJsonAsync<JsonElement>(Duties)).GetProperty("items")[0].GetProperty("slots")[0];
        invited.GetProperty("assignedTrainerId").GetGuid().Should().NotBe(candidateId);
        var answer = new { trainingSessionId, invitationId = invited.GetProperty("invitationId").GetGuid(), accept = true };
        (await owner.PostAsJsonAsync(Duties + "/answer", answer)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await colleague.PostAsJsonAsync(Duties + "/answer", answer)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var assigned = (await owner.GetFromJsonAsync<JsonElement>(Duties)).GetProperty("items")[0].GetProperty("slots")[0];
        assigned.GetProperty("assignedTrainerId").GetGuid().Should().Be(candidateId);
        (await colleague.GetAsync($"/TrainingSession/{trainingSessionId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await owner.GetAsync($"/TrainingSession/{trainingSessionId}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// SES-36, SES-37. Both hosts let the trainer take an absence back while no colleague agreed, and return
    /// a class a colleague agreed to teach with that colleague's answer alone.
    /// </summary>
    /// <param name="accept">Whether the colleague gives the class back.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReportedAbsence_IsTakenBackAlone_AndAColleaguesClassWithTheirConsent(bool accept)
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var colleague = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var ownerId = (await owner.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        var candidateId = (await colleague.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        var trainingSessionId = await APublishedSessionOfAsync(owner);
        var shown = await SlotAsync(owner);
        var occurrenceId = shown.GetProperty("occurrenceId").GetGuid();
        var own = new { trainingSessionId, occurrenceId, expectedStart = shown.GetProperty("startsAt").GetDateTimeOffset() };
        var proposal = new { trainingSessionId, candidateId, occurrenceIds = new[] { occurrenceId }, qualificationConfirmed = true };

        await ShouldAnswerAsync(owner, "/propose", proposal, HttpStatusCode.NoContent);
        var asked = await SlotAsync(colleague);
        asked.GetProperty("canTakeBack").GetBoolean().Should().BeFalse();
        (await SlotAsync(owner)).GetProperty("canTakeBack").GetBoolean().Should().BeTrue();
        await ShouldAnswerAsync(owner, "/take-back", own with { occurrenceId = Guid.Empty }, HttpStatusCode.BadRequest);
        await ShouldAnswerAsync(colleague, "/take-back", own, HttpStatusCode.NotFound);
        await ShouldAnswerAsync(owner, "/request-return", own, HttpStatusCode.Conflict);
        (await owner.PostAsJsonAsync("/Administration/replacements/take-back", own)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await ShouldAnswerAsync(owner, "/take-back", own, HttpStatusCode.NoContent);
        await ShouldAnswerAsync(owner, "/take-back", own, HttpStatusCode.Conflict);
        await ShouldAnswerAsync(colleague, "/answer", Answer(asked, true), HttpStatusCode.Conflict);
        (await SlotAsync(owner)).GetProperty("needsReplacement").GetBoolean().Should().BeFalse();

        await ShouldAnswerAsync(owner, "/propose", new { trainingSessionId, proposal.occurrenceIds }, HttpStatusCode.NoContent);
        (await SlotAsync(owner)).GetProperty("needsReplacement").GetBoolean().Should().BeTrue();
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);
        (await administrator.PostAsJsonAsync("/Administration/replacements/take-back", own)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SlotAsync(owner)).GetProperty("needsReplacement").GetBoolean().Should().BeFalse();

        await ShouldAnswerAsync(owner, "/propose", proposal, HttpStatusCode.NoContent);
        await ShouldAnswerAsync(colleague, "/answer", Answer(await SlotAsync(colleague), true), HttpStatusCode.NoContent);
        await ShouldAnswerAsync(owner, "/propose", proposal with { candidateId = ownerId }, HttpStatusCode.BadRequest);
        await ShouldAnswerAsync(colleague, "/request-return", own, HttpStatusCode.NotFound);
        (await SlotAsync(owner)).GetProperty("canRequestReturn").GetBoolean().Should().BeTrue();
        await ShouldAnswerAsync(owner, "/request-return", own, HttpStatusCode.NoContent);
        var question = await SlotAsync(colleague);
        question.GetProperty("askedBack").GetBoolean().Should().BeTrue();
        await ShouldAnswerAsync(owner, "/answer", Answer(question, true), HttpStatusCode.NotFound);
        await ShouldAnswerAsync(colleague, "/answer", Answer(question, accept), HttpStatusCode.NoContent);

        (await SlotAsync(owner)).GetProperty("assignedTrainerId").GetGuid().Should().Be(accept ? ownerId : candidateId);

        object Answer(JsonElement slot, bool accepted)
            => new { trainingSessionId, invitationId = slot.GetProperty("invitationId").GetGuid(), accept = accepted };
    }

    /// <summary>
    /// SES-38. A class a colleague agreed to teach is asked of nobody else, by the trainer or the administration.
    /// The colleague alone gives it up, and the trainer may then ask somebody.
    /// </summary>
    [Fact]
    public async Task AColleaguesClass_IsAskedOfNobodyElse_UntilTheyGiveItUp()
    {
        const string held = "TrainingSession.HeldByAColleague";
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var colleague = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var other = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var candidateId = await TrainerIdAsync(colleague);
        var trainingSessionId = await APublishedSessionOfAsync(owner);
        var shown = await SlotAsync(owner);
        var occurrenceId = shown.GetProperty("occurrenceId").GetGuid();
        var own = new { trainingSessionId, occurrenceId, expectedStart = shown.GetProperty("startsAt").GetDateTimeOffset() };
        var proposal = new { trainingSessionId, candidateId, occurrenceIds = new[] { occurrenceId }, qualificationConfirmed = true };
        await ShouldAnswerAsync(owner, "/propose", proposal, HttpStatusCode.NoContent);
        await ShouldAnswerAsync(colleague, "/give-up", own, HttpStatusCode.NotFound);
        var invitationId = (await SlotAsync(colleague)).GetProperty("invitationId").GetGuid();
        await ShouldAnswerAsync(colleague, "/answer", new { trainingSessionId, invitationId, accept = true }, HttpStatusCode.NoContent);

        var another = proposal with { candidateId = await TrainerIdAsync(other) };
        var report = new { trainingSessionId, proposal.occurrenceIds };
        foreach (var (client, route) in new[] { (owner, Duties), (administrator, "/Administration/replacements") })
        {
            await ShouldBeRefusedAsync(await client.PostAsJsonAsync(route + "/propose", another), held);
            await ShouldBeRefusedAsync(await client.PostAsJsonAsync(route + "/propose", report), held);
        }

        var taught = await SlotAsync(owner);
        taught.GetProperty("heldByAColleague").GetBoolean().Should().BeTrue();
        taught.GetProperty("canPropose").GetBoolean().Should().BeFalse();
        taught.GetProperty("canGiveUp").GetBoolean().Should().BeFalse();
        var mine = await SlotAsync(colleague);
        mine.GetProperty("canGiveUp").GetBoolean().Should().BeTrue();
        mine.GetProperty("heldByAColleague").GetBoolean().Should().BeFalse();

        await ShouldAnswerAsync(colleague, "/give-up", own with { occurrenceId = Guid.Empty }, HttpStatusCode.BadRequest);
        await ShouldAnswerAsync(owner, "/give-up", own, HttpStatusCode.NotFound);
        await ShouldAnswerAsync(other, "/give-up", own, HttpStatusCode.NotFound);
        (await administrator.PostAsJsonAsync(Duties + "/give-up", own)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await ShouldAnswerAsync(colleague, "/give-up", own with { expectedStart = own.expectedStart.AddMinutes(1) }, HttpStatusCode.Conflict);
        await ShouldAnswerAsync(colleague, "/give-up", own, HttpStatusCode.NoContent);
        await ShouldAnswerAsync(colleague, "/give-up", own, HttpStatusCode.NotFound);

        var open = await SlotAsync(owner);
        open.GetProperty("heldByAColleague").GetBoolean().Should().BeFalse();
        open.GetProperty("needsReplacement").GetBoolean().Should().BeTrue();
        open.GetProperty("canTakeBack").GetBoolean().Should().BeTrue();
        await ShouldAnswerAsync(owner, "/propose", another, HttpStatusCode.NoContent);

        static async Task<Guid> TrainerIdAsync(HttpClient client)
            => (await client.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();

        static async Task ShouldBeRefusedAsync(HttpResponseMessage response, string code)
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).Should().Contain(code);
        }
    }

    /// <summary>
    /// NOT-54. Whoever postpones a class a colleague agreed to teach, that colleague is told by email, and the
    /// trainer still receives the notice of theirs.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APostponedClass_IsToldToTheColleagueWhoHeldIt(bool administration)
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var colleague = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var candidateId = (await colleague.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        var trainingSessionId = await APublishedSessionOfAsync(owner);
        var shown = await SlotAsync(owner);
        var occurrenceId = shown.GetProperty("occurrenceId").GetGuid();
        await ShouldAnswerAsync(owner, "/propose",
            new { trainingSessionId, candidateId, occurrenceIds = new[] { occurrenceId }, qualificationConfirmed = true },
            HttpStatusCode.NoContent);
        var invitationId = (await SlotAsync(colleague)).GetProperty("invitationId").GetGuid();
        await ShouldAnswerAsync(colleague, "/answer", new { trainingSessionId, invitationId, accept = true }, HttpStatusCode.NoContent);

        var organizer = administration ? await AuthHelper.SignInAsAdministratorAsync(Factory) : owner;
        (await organizer.PostAsJsonAsync((administration ? "/Administration/replacements" : Duties) + "/postpone",
                new { trainingSessionId, occurrenceId, expectedStart = shown.GetProperty("startsAt").GetDateTimeOffset() }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await Mailbox.WaitForEmailAsync(Factory, await AddressAsync(colleague), "The class you agreed to teach is postponed"))
            .Should().Contain("Your time is free");
        (await Mailbox.WaitForEmailAsync(Factory, await AddressAsync(owner), "Class postponed. A new date will follow."))
            .Should().NotContain("Your time is free");

        static async Task<string> AddressAsync(HttpClient client)
            => (await client.GetFromJsonAsync<JsonElement>("/Auth/me")).GetProperty("email").GetString()!;
    }

    /// <summary>
    /// NOT-55. A colleague holds three classes. One is canceled alone, then the whole session: they receive one email
    /// for each cancellation, even though both classes were asked back, and never the note of the trainer.
    /// </summary>
    [Fact]
    public async Task ACanceledSession_IsToldOnceToTheColleagueWhoHeldItsClasses()
    {
        const string classCanceled = "One of your classes is canceled";
        const string sessionCanceled = "A session you agreed to teach in is canceled";
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var colleague = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var candidateId = (await colleague.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var trainingSessionId = await APublishedSessionOfAsync(owner, "A training taught together", new SessionPlan(
            PlanningDay, "09:00:00", "12:00:00", today.AddDays(-1), "09:00:00", today.AddDays(20), "18:00:00", 2), weeklyRepeats: 2);
        var slots = (await owner.GetFromJsonAsync<JsonElement>(Duties)).GetProperty("items")[0].GetProperty("slots").EnumerateArray()
            .Select(slot => new
            {
                trainingSessionId,
                occurrenceId = slot.GetProperty("occurrenceId").GetGuid(),
                expectedStart = slot.GetProperty("startsAt").GetDateTimeOffset()
            }).ToArray();
        await ShouldAnswerAsync(owner, "/propose",
            new { trainingSessionId, candidateId, occurrenceIds = slots.Select(slot => slot.occurrenceId), qualificationConfirmed = true },
            HttpStatusCode.NoContent);
        var invitationId = (await SlotAsync(colleague)).GetProperty("invitationId").GetGuid();
        await ShouldAnswerAsync(colleague, "/answer", new { trainingSessionId, invitationId, accept = true }, HttpStatusCode.NoContent);
        await ShouldAnswerAsync(owner, "/request-return", slots[0], HttpStatusCode.NoContent);
        await ShouldAnswerAsync(owner, "/request-return", slots[1], HttpStatusCode.NoContent);

        await ShouldAnswerAsync(owner, "/cancel",
            new { trainingSessionId, slots[0].occurrenceId, slots[0].expectedStart, cause = "Other" }, HttpStatusCode.NoContent);
        (await owner.PostAsJsonAsync($"/TrainingSession/{trainingSessionId}/cancel", new { cause = "TrainerUnavailable", note = "Taken ill." }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var address = (await colleague.GetFromJsonAsync<JsonElement>("/Auth/me")).GetProperty("email").GetString()!;
        (await Mailbox.WaitForEmailAsync(Factory, address, classCanceled)).Should().Contain("You no longer need to reply");
        var notice = await Mailbox.WaitForEmailAsync(Factory, address, sessionCanceled);
        notice.Should().Contain(English(PlanningDay.AddDays(7))).And.Contain(English(PlanningDay.AddDays(14)))
            .And.NotContain(English(PlanningDay), "that class was canceled before, with an email of its own")
            .And.Contain("Your time is free").And.Contain("You no longer need to reply").And.NotContain("Taken ill.");
        (await Mailbox.NothingEverArrivesAsync(Factory, address, "You no longer need to reply to the request to give this class back"))
            .Should().BeTrue("each cancellation already says it");

        static string English(DateOnly day) => day.ToString("D", CultureInfo.GetCultureInfo("en"));
    }

    private const string Duties = "/TrainerReplacement";

    private static async Task ShouldAnswerAsync(HttpClient client, string action, object body, HttpStatusCode expected)
        => (await client.PostAsJsonAsync(Duties + action, body)).StatusCode.Should().Be(expected, action);

    private static async Task<JsonElement> SlotAsync(HttpClient client)
        => (await client.GetFromJsonAsync<JsonElement>(Duties)).GetProperty("items")[0].GetProperty("slots")[0];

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
