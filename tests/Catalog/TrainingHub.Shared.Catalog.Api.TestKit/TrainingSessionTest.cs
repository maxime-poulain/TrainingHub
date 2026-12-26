using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// Creating a training session, planning its occurrences, describing it and publishing it over HTTP,
/// on both hosts.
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
    where TFactory : IResettableDatabase, IServiceScopeSource, IHttpClientSource, IClockSource
{
    // An eligible week following the enrollment period.
    private static readonly DateOnly Day = SessionJourneys.PlanningDay;

    /// <summary>Two trainers can select the same room in drafts but only one can reserve it.</summary>
    [Fact]
    public async Task ConcurrentPublicationsReserveTheRoomOnce()
    {
        var first = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var second = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var firstUrl = await ReadyInRoomAsync(first, " brU-a ");
        var secondUrl = await ReadyInRoomAsync(second, "BRU-A");

        var attempts = await Task.WhenAll(first.PostAsync($"{firstUrl}/publish", null),
            second.PostAsync($"{secondUrl}/publish", null));

        attempts.Count(response => response.StatusCode == HttpStatusCode.NoContent).Should().Be(1);
        await ShouldBeRefusedWithAsync(attempts.Single(response => response.StatusCode != HttpStatusCode.NoContent),
            HttpStatusCode.BadRequest, "TrainingSession.RoomUnavailable");
    }

    private static async Task<string> ReadyInRoomAsync(HttpClient trainer, string roomCode)
    {
        var url = $"/TrainingSession/{await AReadySessionOfAsync(trainer)}";
        var response = await trainer.PutWithIfMatchAsync($"{url}/delivery", new
        {
            mode = "Onsite",
            place = new { roomCode, street = "Rue de la Loi 16", postalCode = "1000", city = "Brussels" },
            onsiteCapacity = 12
        }, await trainer.GetETagAsync(url));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var session = await trainer.GetFromJsonAsync<JsonElement>(url);
        session.GetProperty("delivery").GetProperty("place").GetProperty("roomCode").GetString().Should().Be("BRU-A");
        return url;
    }

    // Enrollment opens tomorrow and closes three weeks later, at hours that always exist.
    private static readonly DateOnly EnrollmentOpensOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);

    private static readonly object AHybridDelivery = new
    {
        mode = "Hybrid",
        place = new { venueName = "Residence Palace", street = "Rue de la Loi 16", postalCode = "1000", city = "Brussels" },
        onsiteCapacity = 12,
        remoteRoom = new { url = "https://meet.example.com/session" }
    };

    // Four hundred and fifty euros excluding VAT, at the standard Belgian rate.
    private static readonly object APrice = new { amountExcludingVat = 450m, vatRate = 21 };

    private static readonly object AnEnrollmentPeriod = new
    {
        opensOn = EnrollmentOpensOn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        opensAt = "09:00:00",
        closesOn = EnrollmentOpensOn.AddDays(21).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        closesAt = "18:00:00"
    };

    /// <summary>
    /// A trainer reads their sessions of a training; another trainer reads an empty page for the
    /// same training, as if it had none.
    /// </summary>
    [Fact]
    public async Task TheSessionsOfATraining_AreReadByItsTrainerAlone()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await ATrainingOfAsync(trainer, "A training planned twice");
        var first = await (await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId })).Content.ReadFromJsonAsync<Guid>();
        var second = await (await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId })).Content.ReadFromJsonAsync<Guid>();
        var stranger = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var page = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/trainings/{trainingId}");

        page.GetProperty("items").EnumerateArray().Select(session => session.GetProperty("id").GetGuid())
            .Should().BeEquivalentTo([second, first]);
        page.GetProperty("items")[0].GetProperty("status").GetString().Should().Be("Draft");
        (await stranger.GetFromJsonAsync<JsonElement>($"/TrainingSession/trainings/{trainingId}"))
            .GetProperty("totalCount").GetInt32().Should().Be(0);
    }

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
        session.GetProperty("onsiteSeatsTaken").GetInt32().Should().Be(0);
        session.GetProperty("remoteSeatsTaken").GetInt32().Should().Be(0);
        session.GetProperty("enrollmentHasBegun").GetBoolean().Should().BeFalse();
        session.GetProperty("enrollmentSettled").GetBoolean().Should().BeFalse();
        session.GetProperty("keptForItsParticipants").GetBoolean().Should().BeFalse();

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
    /// A session of a training that suggests a price starts from it, and keeps its own price when
    /// the training suggests another afterwards (ADR 0125).
    /// </summary>
    [Fact]
    public async Task ASession_StartsFromThePriceItsTrainingSuggests_ThenKeepsItsOwn()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var created = await trainer.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("A training that suggests a price", indicativePrice: TrainingRequests.AnIndicativePrice()));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var trainingId = await created.Content.ReadFromJsonAsync<Guid>();

        var started = await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId });
        started.StatusCode.Should().Be(HttpStatusCode.Created);
        var url = $"/TrainingSession/{await started.Content.ReadFromJsonAsync<Guid>()}";

        var edited = await trainer.PutWithIfMatchAsync(
            $"/Training/{trainingId}",
            TrainingRequests.ValidEdition("A training that suggests a price"),
            await trainer.GetETagAsync($"/Training/{trainingId}"));
        edited.StatusCode.Should().Be(HttpStatusCode.OK);

        var price = (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("price");
        price.GetProperty("amountExcludingVat").GetDecimal().Should().Be(450m);
        price.GetProperty("vatRate").GetInt32().Should().Be(21);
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

    /// <summary>A conflicting last slot keeps the first free and preserves the session version.</summary>
    [Fact]
    public async Task RepeatedOccurrences_ConfirmTheEntireSelectionOrNothing()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var stranger = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var session = await ASessionOfAsync(trainer);
        var other = await ASessionOfAsync(trainer, "An evening class");
        var url = $"/TrainingSession/{session}";
        var preview = $"{url}/occurrences/preview?day={SessionJourneys.Iso(Day)}&startsAt=21:00:00&endsAt=00:00:00&count=2&pattern=Weekly";
        var batch = $"{url}/occurrences/batch";
        var first = new { day = Day, startsAt = "21:00:00", endsAt = "00:00:00" };
        var last = new { day = Day.AddDays(7), startsAt = "21:00:00", endsAt = "00:00:00" };
        var selection = new { occurrences = new[] { first, last } };
        var version = await trainer.GetETagAsync(url);

        (await stranger.GetAsync(preview)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await stranger.PostAsJsonAsync(batch, selection)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await trainer.PostAsJsonAsync(batch, new { occurrences = Array.Empty<object>() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var dates = await trainer.GetFromJsonAsync<JsonElement>(preview);
        dates.GetProperty("occurrences").EnumerateArray().Select(item => item.GetProperty("day").GetString())
            .Should().Equal(SessionJourneys.Iso(first.day), SessionJourneys.Iso(last.day));
        (await trainer.PostAsJsonAsync($"/TrainingSession/{other}/occurrences", last))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        var refused = await trainer.PostAsJsonAsync(batch, selection);
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var failure = (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("domainErrors")[0];
        failure.GetProperty("errorCode").GetString().Should().Be("TrainerCalendar.Overlap");
        failure.GetProperty("itemIndex").GetInt32().Should().Be(1);
        (await trainer.GetETagAsync(url)).Should().Be(version);
        (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("occurrences").GetArrayLength().Should().Be(0);
        var updated = await trainer.GetFromJsonAsync<JsonElement>(preview);
        updated.GetProperty("occurrences").EnumerateArray().Select(item => item.GetProperty("occupied").GetBoolean())
            .Should().Equal(false, true);

        var corrected = new { last.day, startsAt = "20:00:00", endsAt = "21:00:00" };
        (await trainer.PostAsJsonAsync(batch, new { occurrences = new[] { first, corrected } }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.GetETagAsync(url)).Should().NotBe(version);
        var stored = await trainer.GetFromJsonAsync<JsonElement>(url);
        stored.GetProperty("occurrences").EnumerateArray().Select(item => item.GetProperty("id").GetGuid())
            .Should().HaveCount(2).And.OnlyHaveUniqueItems();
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

    /// <summary>
    /// A session is described one part at a time, each part an edit of the version the caller
    /// read: every answer carries the next <c>ETag</c>, and the read answers the whole description.
    /// </summary>
    [Fact]
    public async Task ASession_IsDescribedOnTheVersionItWasReadAt_AndReadBackDescribed()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer);
        var url = $"/TrainingSession/{sessionId}";
        var read = await trainer.GetETagAsync(url);

        var delivered = await trainer.PutWithIfMatchAsync($"{url}/delivery", AHybridDelivery, read);
        delivered.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterDelivery = delivered.Headers.ETag!.ToString();
        afterDelivery.Should().NotBe(read, "a change makes a new version");

        var minimum = await trainer.PutWithIfMatchAsync(
            $"{url}/minimum-participants", new { minimumParticipants = 4 }, afterDelivery);
        minimum.StatusCode.Should().Be(HttpStatusCode.OK);

        var priced = await trainer.PutWithIfMatchAsync($"{url}/price", APrice, minimum.Headers.ETag!.ToString());
        priced.StatusCode.Should().Be(HttpStatusCode.OK);

        var enrollment = await trainer.PutWithIfMatchAsync(
            $"{url}/enrollment-period", AnEnrollmentPeriod, priced.Headers.ETag!.ToString());
        enrollment.StatusCode.Should().Be(HttpStatusCode.OK);
        var answered = await enrollment.Content.ReadFromJsonAsync<JsonElement>();
        answered.TryGetProperty("rowVersion", out _).Should().BeFalse("the version travels as an ETag, never in a body");

        var session = await trainer.GetFromJsonAsync<JsonElement>(url);
        var delivery = session.GetProperty("delivery");
        delivery.GetProperty("mode").GetString().Should().Be("Hybrid");
        delivery.GetProperty("place").GetProperty("city").GetString().Should().Be("Brussels");
        delivery.GetProperty("onsiteCapacity").GetInt32().Should().Be(12);
        delivery.GetProperty("remoteRoom").GetProperty("url").GetString().Should().Be("https://meet.example.com/session");
        delivery.TryGetProperty("remoteCapacity", out _).Should().BeFalse("only the room has a capacity");
        session.GetProperty("minimumParticipants").GetInt32().Should().Be(4);
        var price = session.GetProperty("price");
        price.GetProperty("amountExcludingVat").GetDecimal().Should().Be(450m);
        price.GetProperty("vatRate").GetInt32().Should().Be(21);
        price.GetProperty("vat").GetDecimal().Should().Be(94.5m);
        price.GetProperty("amountIncludingVat").GetDecimal().Should().Be(544.5m);

        // Asked for in Brussels local time, answered as instants: nine in the morning there is
        // eight or seven UTC, depending on the season.
        var opensAt = session.GetProperty("enrollmentOpensAt").GetDateTimeOffset();
        opensAt.UtcDateTime.Should().BeOneOf(
            EnrollmentOpensOn.ToDateTime(new TimeOnly(8, 0), DateTimeKind.Utc),
            EnrollmentOpensOn.ToDateTime(new TimeOnly(7, 0), DateTimeKind.Utc));
        session.GetProperty("enrollmentClosesAt").GetDateTimeOffset().Should().BeAfter(opensAt);
    }

    /// <summary>
    /// An edit made on a version somebody else has since changed is refused rather than applied
    /// over their change, and an edit that names no version at all is refused before it is read.
    /// </summary>
    [Fact]
    public async Task ADescription_OnAStaleVersion_FailsItsPrecondition_AndWithoutOne_IsRequiredToSendIt()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer);
        var url = $"/TrainingSession/{sessionId}";
        var stale = await trainer.GetETagAsync(url);
        (await trainer.PutWithIfMatchAsync($"{url}/minimum-participants", new { minimumParticipants = 4 }, stale))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var overTheirChange = await trainer.PutWithIfMatchAsync(
            $"{url}/minimum-participants", new { minimumParticipants = 6 }, stale);
        var unconditional = await trainer.PutAsJsonAsync($"{url}/delivery", AHybridDelivery);

        overTheirChange.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        unconditional.StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);
        (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("minimumParticipants").GetInt32()
            .Should().Be(4, "the stale edit wrote nothing");
    }

    /// <summary>
    /// A delivery mode the domain does not spell leaves as a 400 carrying its own code; a mode sent
    /// without the parts it needs, as the delivery's.
    /// </summary>
    [Fact]
    public async Task ADelivery_TheSessionRefuses_IsABadRequestCarryingItsCode()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer);
        var url = $"/TrainingSession/{sessionId}";

        var unknownMode = await trainer.PutWithIfMatchAsync(
            $"{url}/delivery", new { mode = "Online", remoteRoom = new { url = "https://meet.example.com/session" } },
            await trainer.GetETagAsync(url));
        var onsiteWithoutAPlace = await trainer.PutWithIfMatchAsync(
            $"{url}/delivery", new { mode = "Onsite", onsiteCapacity = 12 }, await trainer.GetETagAsync(url));

        await ShouldBeRefusedWithAsync(unknownMode, HttpStatusCode.BadRequest, "TrainingSession.UnknownDeliveryMode");
        await ShouldBeRefusedWithAsync(onsiteWithoutAPlace, HttpStatusCode.BadRequest, "TrainingSession.InvalidDelivery");
    }

    /// <summary>
    /// A place is sent whole or not at all: the contract refuses one without its city, rather than
    /// letting the domain guess whether a place was meant.
    /// </summary>
    [Fact]
    public async Task APlace_MissingPartOfItsAddress_IsRefusedByTheContract()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer);
        var url = $"/TrainingSession/{sessionId}";

        var response = await trainer.PutWithIfMatchAsync(
            $"{url}/delivery",
            new { mode = "Onsite", place = new { street = "Rue de la Loi 16", postalCode = "1000" }, onsiteCapacity = 12 },
            await trainer.GetETagAsync(url));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errors").EnumerateObject().Select(error => error.Name)
            .Should().Contain("Place.City");
    }

    /// <summary>
    /// The contract refuses an enrollment period missing one of its ends, rather than reading a
    /// default day or time.
    /// </summary>
    [Fact]
    public async Task AnEnrollmentPeriod_MissingAnEnd_IsRefusedByTheContract()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer);
        var url = $"/TrainingSession/{sessionId}";

        var response = await trainer.PutWithIfMatchAsync(
            $"{url}/enrollment-period", new { opensOn = "2030-01-15", opensAt = "09:00:00" },
            await trainer.GetETagAsync(url));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errors").EnumerateObject().Select(error => error.Name)
            .Should().Contain(["ClosesOn", "ClosesAt"]);
    }

    /// <summary>
    /// A ready session is published and unpublished, each once: doing either twice answers a
    /// conflict, as for a training, and the read says where the session stands.
    /// </summary>
    [Fact]
    public async Task AReadySession_IsPublished_ThenTakenBackToADraft()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await AReadySessionOfAsync(trainer);
        var url = $"/TrainingSession/{sessionId}";

        (await trainer.PostAsync($"{url}/publish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("status").GetString().Should().Be("Published");
        (await trainer.PostAsync($"{url}/publish", content: null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await trainer.PostAsync($"{url}/unpublish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var draft = await trainer.GetFromJsonAsync<JsonElement>(url);
        draft.GetProperty("status").GetString().Should().Be("Draft");
        draft.GetProperty("occurrences").EnumerateArray().Should().ContainSingle("a draft keeps what it said");
        (await trainer.PostAsync($"{url}/unpublish", content: null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>
    /// AC-SES-19. A colleague who has yet to answer holds the session as it is published. Once they
    /// decline, its trainer takes it back to a draft and may publish it again.
    /// </summary>
    [Fact]
    public async Task ASessionWhoseColleagueDeclined_ReturnsToDraft_ButNotWhileTheyMayAnswer()
    {
        var (trainer, colleague, sessionId, _) = await ASessionWithAColleagueAskedAsync();
        var url = $"/TrainingSession/{sessionId}";

        await ShouldBeRefusedWithAsync(await trainer.PostAsync($"{url}/unpublish", content: null),
            HttpStatusCode.BadRequest, "TrainingSession.InvalidReplacement");
        (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("status").GetString().Should().Be("Published");
        await ShouldReadAsHeldAsync(true);

        await DeclineAsync(colleague, sessionId);

        await ShouldReadAsHeldAsync(false);
        (await trainer.PostAsync($"{url}/unpublish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var draft = await trainer.GetFromJsonAsync<JsonElement>(url);
        draft.GetProperty("status").GetString().Should().Be("Draft");
        draft.GetProperty("occurrences")[0].GetProperty("assignedToOwner").GetBoolean().Should().BeTrue();
        (await trainer.PostAsync($"{url}/publish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Its trainer reads it on the session and in the list. The public offer says nothing of it.
        async Task ShouldReadAsHeldAsync(bool held)
        {
            var session = await trainer.GetFromJsonAsync<JsonElement>(url);
            session.GetProperty("heldByAReplacement").GetBoolean().Should().Be(held);
            var trainingId = session.GetProperty("trainingId").GetGuid();
            var listed = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/trainings/{trainingId}");
            listed.GetProperty("items").EnumerateArray().Should().ContainSingle()
                .Which.GetProperty("heldByAReplacement").GetBoolean().Should().Be(held);
            (await colleague.GetStringAsync($"/OfferedSession/trainings/{trainingId}")).Should()
                .Contain(sessionId.ToString()).And.NotContain("heldByAReplacement");
        }
    }

    /// <summary>
    /// SES-35. The same class keeps its hours while the colleague may answer. Once they decline, the
    /// trainer who gives it another time is to teach it.
    /// </summary>
    [Fact]
    public async Task AClassWhoseColleagueDeclined_IsItsTrainersAgainOnceMoved()
    {
        var (trainer, colleague, sessionId, occurrenceId) = await ASessionWithAColleagueAskedAsync();
        var url = $"/TrainingSession/{sessionId}";
        var moved = new { day = SessionJourneys.Iso(Day), startsAt = "13:00:00", endsAt = "16:00:00" };

        await ShouldBeRefusedWithAsync(
            await trainer.PutWithIfMatchAsync($"{url}/occurrences/{occurrenceId}", moved, await trainer.GetETagAsync(url)),
            HttpStatusCode.BadRequest, "TrainingSession.InvalidReplacement");

        await DeclineAsync(colleague, sessionId);
        (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("occurrences")[0]
            .GetProperty("assignedToOwner").GetBoolean().Should().BeFalse("the class still seeks a colleague");

        var answer = await trainer.PutWithIfMatchAsync($"{url}/occurrences/{occurrenceId}", moved, await trainer.GetETagAsync(url));

        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        (await answer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("occurrences")[0]
            .GetProperty("assignedToOwner").GetBoolean().Should().BeTrue();
    }

    /// <summary>Both hosts refuse an empty session's return to draft once its first occurrence starts.</summary>
    [Fact]
    public async Task AnEmptySessionUnderWay_CannotReturnToDraft()
    {
        var brussels = TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels");
        var morning = Day.ToDateTime(new TimeOnly(8, 0));
        using var trip = Factory.Clock.TravelTo(new DateTimeOffset(morning, brussels.GetUtcOffset(morning)));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await SessionJourneys.APublishedSessionOfAsync(trainer, "An empty session", new SessionPlan(
            Day: Day, StartsAt: "08:10:00", EndsAt: "09:00:00",
            OpensOn: Day.AddDays(-1), OpensAt: "08:00:00",
            ClosesOn: Day, ClosesAt: "08:10:00", MinimumParticipants: 1));
        var url = $"/TrainingSession/{sessionId}";
        Factory.Clock.Advance(TimeSpan.FromMinutes(11));

        var response = await trainer.PostAsync($"{url}/unpublish", content: null);

        await ShouldBeRefusedWithAsync(response, HttpStatusCode.BadRequest, "TrainingSession.AlreadyStarted");
        (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("status").GetString().Should().Be("Published");
    }

    /// <summary>
    /// Both hosts refuse to move or remove, by an ordinary edit, the class of an empty session that
    /// has begun, so its start is not forgotten and the session does not return to a draft.
    /// </summary>
    [Fact]
    public async Task TheClassOfAnEmptySessionUnderWay_IsNeitherMovedNorRemoved()
    {
        var brussels = TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels");
        var morning = Day.ToDateTime(new TimeOnly(8, 0));
        using var trip = Factory.Clock.TravelTo(new DateTimeOffset(morning, brussels.GetUtcOffset(morning)));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await SessionJourneys.APublishedSessionOfAsync(trainer, "An empty session under way", new SessionPlan(
            Day: Day, StartsAt: "08:10:00", EndsAt: "09:00:00",
            OpensOn: Day.AddDays(-1), OpensAt: "08:00:00",
            ClosesOn: Day, ClosesAt: "08:10:00", MinimumParticipants: 1));
        var url = $"/TrainingSession/{sessionId}";
        Factory.Clock.Advance(TimeSpan.FromMinutes(11));
        await UntilItsEnrollmentIsSettledAsync(trainer, url);
        var before = (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("occurrences")[0];
        var occurrence = $"{url}/occurrences/{before.GetProperty("id").GetGuid()}";
        var version = await trainer.GetETagAsync(url);

        var move = await trainer.PutWithIfMatchAsync(
            occurrence, new { day = Day.AddDays(7), startsAt = "09:00:00", endsAt = "12:00:00" }, version);
        using var request = new HttpRequestMessage(HttpMethod.Delete, occurrence);
        request.Headers.TryAddWithoutValidation("If-Match", version);
        var removal = await trainer.SendAsync(request);

        await ShouldBeRefusedWithAsync(move, HttpStatusCode.BadRequest, "TrainingSession.OccurrenceBegun");
        await ShouldBeRefusedWithAsync(removal, HttpStatusCode.BadRequest, "TrainingSession.OccurrenceBegun");
        (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("occurrences")[0]
            .GetProperty("startsAt").GetDateTimeOffset().Should().Be(before.GetProperty("startsAt").GetDateTimeOffset());
        (await trainer.GetETagAsync(url)).Should().Be(version, "a refusal saves nothing");
        await ShouldBeRefusedWithAsync(await trainer.PostAsync($"{url}/unpublish", content: null),
            HttpStatusCode.BadRequest, "TrainingSession.AlreadyStarted");
    }

    /// <summary>
    /// A session whose training its trainer withdrew from the catalog is refused, with the
    /// session's own code: the Catalog answers the fact, across the boundary of two contexts, and
    /// the session decides.
    /// </summary>
    [Fact]
    public async Task ASession_WhoseTrainingIsNotOnOffer_IsRefused()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await ATrainingOfAsync(trainer);
        var sessionId = await AReadySessionOfAsync(trainer, trainingId);
        (await trainer.PostAsync($"/Training/{trainingId}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var response = await trainer.PostAsync($"/TrainingSession/{sessionId}/publish", content: null);

        await ShouldBeRefusedWithAsync(response, HttpStatusCode.BadRequest, "TrainingSession.TrainingNotOnOffer");
    }

    /// <summary>
    /// An empty session hears of everything it lacks in one answer, the minimum of participants
    /// included.
    /// </summary>
    [Fact]
    public async Task AnEmptySession_IsRefused_WithEverythingItLacks()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer);

        var response = await trainer.PostAsync($"/TrainingSession/{sessionId}/publish", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("domainErrors").EnumerateArray()
            .Select(error => error.GetProperty("errorCode").GetString())
            .Should().Contain(
            [
                "TrainingSession.NoOccurrence",
                "TrainingSession.NoDelivery",
                "TrainingSession.NoEnrollmentPeriod",
                "TrainingSession.NoMinimumParticipants",
                "TrainingSession.NoPrice"
            ]);
    }

    /// <summary>
    /// Unpublishing the training keeps one session for its participants and cancels the empty one.
    /// Both decisions reach Scheduling in the same commit (ADR 0174), whether the training goes back
    /// to a draft by its own route or by an edition that also empties a text (ADR 0226).
    /// </summary>
    /// <param name="byEdition">Whether the trainer goes through the edition.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnpublishingATraining_KeepsTheOccupiedSessionAndCancelsTheEmptyOne(bool byEdition)
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var occupied = await SessionJourneys.APublishedSessionOfAsync(trainer);
        var trainingId = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{occupied}"))
            .GetProperty("trainingId").GetGuid();
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        (await SessionJourneys.EnrollAsync(member, occupied, "Remote")).StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var empty = await created.Content.ReadFromJsonAsync<Guid>();
        var url = $"/TrainingSession/{empty}";
        var planned = await PlanAsync(trainer, empty, "14:00:00", "17:00:00");
        planned.StatusCode.Should().Be(HttpStatusCode.Created);
        var occurrence = await planned.Content.ReadFromJsonAsync<Guid>();
        await DescribeAsync(trainer, url, AnEnrollmentPeriod);
        (await trainer.PostAsync($"{url}/publish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var takenBack = byEdition
            ? await trainer.PutWithIfMatchAsync(
                $"/Training/{trainingId}",
                TrainingRequests.ValidEdition("A training to enroll in", prerequisites: null, status: "Draft"),
                await trainer.GetETagAsync($"/Training/{trainingId}"))
            : await trainer.PostAsync($"/Training/{trainingId}/unpublish", content: null);
        takenBack.IsSuccessStatusCode.Should().BeTrue();

        (await StatusOnceSettledAsync(trainer, empty, "Canceled")).Should().Be("Canceled");
        var canceled = await trainer.GetFromJsonAsync<JsonElement>(url);
        canceled.GetProperty("enrollmentHasBegun").GetBoolean().Should().BeFalse();
        canceled.GetProperty("cancellation").GetProperty("cause").GetString().Should().Be("TrainingWithdrawn");
        await ShouldBeRefusedWithAsync(await trainer.PutAsync($"/Attendance/{empty}/occurrences/{occurrence}", content: null),
            HttpStatusCode.BadRequest, "AttendanceSheet.DayNotHeld");

        var kept = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{occupied}");
        kept.GetProperty("status").GetString().Should().Be("Published");
        kept.GetProperty("keptForItsParticipants").GetBoolean().Should().BeTrue();
        kept.GetProperty("enrollmentHasBegun").GetBoolean().Should().BeTrue();
        kept.GetProperty("remoteSeatsTaken").GetInt32().Should().Be(1);
        var newcomer = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        await ShouldBeRefusedWithAsync(await SessionJourneys.EnrollAsync(newcomer, occupied, "Remote"),
            HttpStatusCode.BadRequest, "TrainingSession.TrainingWithdrawn");
    }

    /// <summary>
    /// A trainer's suspension reaches their sessions through the outbox: a published session is
    /// canceled, and a draft is kept. The administrator acts in the Catalog; Scheduling answers
    /// the committed fact in a consumer of its own, so the read is polled rather than expected at
    /// once.
    /// </summary>
    [Fact]
    public async Task ASuspension_CancelsThePublishedSessions_AndKeepsTheDrafts()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var published = await AReadySessionOfAsync(trainer);
        (await trainer.PostAsync($"/TrainingSession/{published}/publish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var draft = await ASessionOfAsync(trainer, "A training still in preparation");
        var trainerId = (await trainer.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        (await administrator.PostAsJsonAsync(
                $"/Administration/trainers/{trainerId}/suspend", new { reason = "Repeated breaches." }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await StatusOnceSettledAsync(trainer, published, "Canceled")).Should().Be("Canceled",
            "a suspended trainer delivers nothing");
        (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{draft}"))
            .GetProperty("status").GetString().Should().Be("Draft", "a suspension can be undone, and the draft waits");
    }

    /// <summary>
    /// A session whose enrollment has already closed is not published: nobody could join it, and
    /// it would only wait to be canceled below its minimum. A draft may say so; publishing it may not.
    /// </summary>
    [Fact]
    public async Task ASessionWhoseEnrollmentHasAlreadyClosed_IsNotPublished()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer, "A training whose enrollment closed");
        var url = $"/TrainingSession/{sessionId}";
        (await PlanAsync(trainer, sessionId, "09:00:00", "12:00:00")).StatusCode.Should().Be(HttpStatusCode.Created);
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);
        await DescribeAsync(trainer, url, new
        {
            opensOn = yesterday.AddDays(-10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            opensAt = "09:00:00",
            closesOn = yesterday.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            closesAt = "18:00:00"
        });

        var response = await trainer.PostAsync($"{url}/publish", content: null);

        await ShouldBeRefusedWithAsync(response, HttpStatusCode.BadRequest, "TrainingSession.EnrollmentAlreadyClosed");
        (await trainer.GetFromJsonAsync<JsonElement>(url))
            .GetProperty("status").GetString().Should().Be("Draft");
    }

    /// <summary>
    /// A session below its minimum is canceled by the worker each host runs once its enrollment
    /// closes: nobody asks for the settlement, the close makes it due (ADR 0121).
    /// </summary>
    /// <remarks>
    /// Enrollment closes a few seconds after the session is published, read in Brussels the way a
    /// trainer writes it, and the test waits for the close and for the worker's next poll.
    /// </remarks>
    [Fact]
    public async Task ASessionBelowItsMinimum_OnceItsEnrollmentClosed_IsCanceled()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer, "A training nobody enrolled in");
        var url = $"/TrainingSession/{sessionId}";
        (await PlanAsync(trainer, sessionId, "09:00:00", "12:00:00")).StatusCode.Should().Be(HttpStatusCode.Created);
        var brussels = TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels");
        var closes = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow.AddSeconds(10), brussels);
        await DescribeAsync(trainer, url, new
        {
            opensOn = DateOnly.FromDateTime(closes.DateTime).AddDays(-10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            opensAt = "09:00:00",
            closesOn = DateOnly.FromDateTime(closes.DateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            closesAt = closes.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)
        });

        (await trainer.PostAsync($"{url}/publish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await StatusOnceSettledAsync(trainer, sessionId, "Canceled")).Should().Be("Canceled",
            "nobody enrolled, and four were needed");
        var settled = await trainer.GetFromJsonAsync<JsonElement>(url);
        settled.GetProperty("enrollmentSettled").GetBoolean().Should().BeTrue("the session was held to its minimum");
        settled.GetProperty("cancellation").GetProperty("cause").GetString().Should().Be("BelowMinimum",
            "the trainer reads that the system canceled it for its minimum, not a cause of their own");
    }

    /// <summary>
    /// A published session is canceled for a cause its trainer chooses, reads why, and cannot be
    /// canceled twice; a cause only the system records is refused.
    /// </summary>
    [Fact]
    public async Task APublishedSession_IsCanceledForACause_AndReadsWhy()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer, "A training whose session is called off");
        var url = $"/TrainingSession/{sessionId}";
        (await PlanAsync(trainer, sessionId, "09:00:00", "12:00:00")).StatusCode.Should().Be(HttpStatusCode.Created);
        await DescribeAsync(trainer, url, AnEnrollmentPeriod);
        (await trainer.PostAsync($"{url}/publish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await ShouldBeRefusedWithAsync(
            await trainer.PostAsJsonAsync($"{url}/cancel", new { cause = "BelowMinimum" }),
            HttpStatusCode.BadRequest, "TrainingSession.UnknownCancellationCause");

        (await trainer.PostAsJsonAsync($"{url}/cancel", new { cause = "TrainerUnavailable", note = "Taken ill." }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var session = await trainer.GetFromJsonAsync<JsonElement>(url);
        session.GetProperty("status").GetString().Should().Be("Canceled");
        var cancellation = session.GetProperty("cancellation");
        cancellation.GetProperty("cause").GetString().Should().Be("TrainerUnavailable");
        cancellation.GetProperty("byTheSystem").GetBoolean().Should().BeFalse();
        cancellation.GetProperty("note").GetString().Should().Be("Taken ill.");

        (await trainer.PostAsJsonAsync($"{url}/cancel", new { cause = "Other" }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>
    /// A draft is discarded and is gone; a published session is not a draft to discard.
    /// </summary>
    [Fact]
    public async Task ADraft_IsDiscarded_AndAPublishedSessionIsNot()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var draft = await ASessionOfAsync(trainer, "A training whose draft is dropped");
        var published = await ASessionOfAsync(trainer, "A training whose session is kept");
        var publishedUrl = $"/TrainingSession/{published}";
        (await PlanAsync(trainer, published, "09:00:00", "12:00:00")).StatusCode.Should().Be(HttpStatusCode.Created);
        await DescribeAsync(trainer, publishedUrl, AnEnrollmentPeriod);
        (await trainer.PostAsync($"{publishedUrl}/publish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await trainer.DeleteAsync($"/TrainingSession/{draft}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.GetAsync($"/TrainingSession/{draft}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        await ShouldBeRefusedWithAsync(
            await trainer.DeleteAsync(publishedUrl), HttpStatusCode.Conflict, "TrainingSession.NotDraft");
    }

    /// <summary>
    /// An occurrence is moved on the version the caller read and answers the next one, then removed
    /// on that one; without a version, or for an occurrence the session lacks, it is refused.
    /// </summary>
    [Fact]
    public async Task AnOccurrence_IsMovedThenRemoved_OnTheVersionRead()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer, "A training whose hours change");
        var url = $"/TrainingSession/{sessionId}";
        var morning = await (await PlanAsync(trainer, sessionId, "09:00:00", "12:00:00")).Content.ReadFromJsonAsync<Guid>();
        var afternoon = await (await PlanAsync(trainer, sessionId, "14:00:00", "17:00:00")).Content.ReadFromJsonAsync<Guid>();
        var earlier = new { day = Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), startsAt = "08:00:00", endsAt = "11:00:00" };

        (await trainer.PutAsJsonAsync($"{url}/occurrences/{morning}", earlier))
            .StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);
        (await trainer.PutWithIfMatchAsync($"{url}/occurrences/{Guid.NewGuid()}", earlier, await trainer.GetETagAsync(url)))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        var moved = await trainer.PutWithIfMatchAsync($"{url}/occurrences/{morning}", earlier, await trainer.GetETagAsync(url));
        moved.StatusCode.Should().Be(HttpStatusCode.OK);
        var first = (await moved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("occurrences")[0];
        first.GetProperty("id").GetGuid().Should().Be(morning);
        first.GetProperty("reschedules").GetArrayLength().Should().Be(0, "an ordinary edit leaves no trace");

        using var removal = new HttpRequestMessage(HttpMethod.Delete, $"{url}/occurrences/{afternoon}");
        removal.Headers.TryAddWithoutValidation("If-Match", moved.Headers.ETag!.ToString());
        var removed = await trainer.SendAsync(removal);
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await removed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("occurrences").GetArrayLength().Should().Be(1);
    }

    /// <summary>
    /// An occurrence of a published session is rescheduled, and the session reads its history:
    /// the previous hours, the reason and the trainer's note.
    /// </summary>
    [Fact]
    public async Task APublishedOccurrence_IsRescheduled_AndReadsItsHistory()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(trainer, "A training whose session moves a day");
        var url = $"/TrainingSession/{sessionId}";
        var occurrenceId = await (await PlanAsync(trainer, sessionId, "09:00:00", "12:00:00")).Content.ReadFromJsonAsync<Guid>();
        await DescribeAsync(trainer, url, AnEnrollmentPeriod);
        (await trainer.PostAsync($"{url}/publish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var before = (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("occurrences")[0];
        var nextDay = Day.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        await ShouldBeRefusedWithAsync(
            await trainer.PostAsJsonAsync($"{url}/occurrences/{occurrenceId}/reschedule",
                new { day = nextDay, startsAt = "09:00:00", endsAt = "12:00:00", reason = "Illness" }),
            HttpStatusCode.BadRequest, "TrainingSession.UnknownRescheduleReason");

        (await trainer.PostAsJsonAsync($"{url}/occurrences/{occurrenceId}/reschedule",
                new { day = nextDay, startsAt = "09:00:00", endsAt = "12:00:00", reason = "Planned", note = "The room is taken." }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var occurrence = (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("occurrences")[0];
        var reschedule = occurrence.GetProperty("reschedules")[0];
        reschedule.GetProperty("previousStartsAt").GetDateTimeOffset()
            .Should().Be(before.GetProperty("startsAt").GetDateTimeOffset());
        reschedule.GetProperty("startsAt").GetDateTimeOffset().Should().Be(occurrence.GetProperty("startsAt").GetDateTimeOffset());
        reschedule.GetProperty("reason").GetString().Should().Be("Planned");
        reschedule.GetProperty("note").GetString().Should().Be("The room is taken.");
    }

    /// <summary>
    /// Somebody else's session is not found, whatever is asked of it — read, planned in, described,
    /// published, unpublished, canceled, discarded, or any of its occurrences moved, removed or
    /// rescheduled — and nothing of it changes (ADR 0122).
    /// </summary>
    /// <remarks>
    /// One list for every address a session has, so a new one is a line here: the intruder sends
    /// the owner's own version where an edit asks for one, so a 404 cannot be a stale-version
    /// refusal in disguise.
    /// </remarks>
    [Fact]
    public async Task SomebodyElsesSession_IsNotFound_WhateverIsAskedOfIt()
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await ASessionOfAsync(owner, "A training somebody else plans");
        var url = $"/TrainingSession/{sessionId}";
        var occurrenceId = await (await PlanAsync(owner, sessionId, "09:00:00", "12:00:00")).Content.ReadFromJsonAsync<Guid>();
        await DescribeAsync(owner, url, AnEnrollmentPeriod);
        var version = await owner.GetETagAsync(url);
        var intruder = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var hours = new { day = Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), startsAt = "13:00:00", endsAt = "16:00:00" };
        var occurrence = $"{url}/occurrences/{occurrenceId}";

        var requests = new (HttpMethod Method, string Address, object? Body, bool Versioned)[]
        {
            (HttpMethod.Get, url, null, false),
            (HttpMethod.Post, $"{url}/occurrences", hours, false),
            (HttpMethod.Put, $"{url}/delivery", AHybridDelivery, true),
            (HttpMethod.Put, $"{url}/enrollment-period", AnEnrollmentPeriod, true),
            (HttpMethod.Put, $"{url}/minimum-participants", new { minimumParticipants = 2 }, true),
            (HttpMethod.Put, $"{url}/price", APrice, true),
            (HttpMethod.Post, $"{url}/publish", null, false),
            (HttpMethod.Post, $"{url}/unpublish", null, false),
            (HttpMethod.Post, $"{url}/cancel", new { cause = "Other" }, false),
            (HttpMethod.Delete, url, null, false),
            (HttpMethod.Put, occurrence, hours, true),
            (HttpMethod.Delete, occurrence, null, true),
            (HttpMethod.Post, $"{occurrence}/reschedule", new { hours.day, hours.startsAt, hours.endsAt, reason = "Unforeseen" }, false),
        };

        foreach (var (method, address, body, versioned) in requests)
        {
            using var request = new HttpRequestMessage(method, address);
            if (body is not null)
            {
                request.Content = JsonContent.Create(body);
            }

            if (versioned)
            {
                request.Headers.TryAddWithoutValidation("If-Match", version);
            }

            (await intruder.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.NotFound, $"{method} {address} is not the intruder's");
        }

        (await owner.GetETagAsync(url)).Should().Be(version, "nothing the intruder asked changed the session");
        var session = await owner.GetFromJsonAsync<JsonElement>(url);
        session.GetProperty("status").GetString().Should().Be("Draft");
        session.GetProperty("occurrences").GetArrayLength().Should().Be(1);
    }

    // Says how the session is delivered, that four participants are needed, what a seat costs, and when enrollment
    // runs, each on the version the previous change answered.
    private static async Task DescribeAsync(HttpClient trainer, string url, object enrollmentPeriod)
    {
        var version = await trainer.GetETagAsync(url);
        foreach (var (part, body) in new (string, object)[]
                 {
                     ("delivery", AHybridDelivery),
                     ("minimum-participants", new { minimumParticipants = 4 }),
                     ("price", APrice),
                     ("enrollment-period", enrollmentPeriod)
                 })
        {
            var described = await trainer.PutWithIfMatchAsync($"{url}/{part}", body, version);
            described.StatusCode.Should().Be(HttpStatusCode.OK);
            version = described.Headers.ETag!.ToString();
        }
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

    // A session that says everything publication asks of it: one occurrence, a delivery, an
    // enrollment period closing three weeks before it, and a minimum, each edit on the version the
    // previous one answered.
    private static async Task<Guid> AReadySessionOfAsync(HttpClient trainer, Guid? trainingId = null)
    {
        var created = await trainer.PostAsJsonAsync(
            "/TrainingSession", new { trainingId = trainingId ?? await ATrainingOfAsync(trainer) });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var sessionId = await created.Content.ReadFromJsonAsync<Guid>();
        var url = $"/TrainingSession/{sessionId}";

        (await PlanAsync(trainer, sessionId, "09:00:00", "12:00:00")).StatusCode.Should().Be(HttpStatusCode.Created);

        await DescribeAsync(trainer, url, AnEnrollmentPeriod);

        return sessionId;
    }

    // A published session nobody enrolled in, whose trainer has just asked a colleague to teach its only class.
    private async Task<(HttpClient Trainer, HttpClient Colleague, Guid SessionId, Guid OccurrenceId)> ASessionWithAColleagueAskedAsync()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await AReadySessionOfAsync(trainer);
        var url = $"/TrainingSession/{sessionId}";
        (await trainer.PostAsync($"{url}/publish", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var occurrenceId = (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("occurrences")[0].GetProperty("id").GetGuid();
        var colleague = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var candidateId = (await colleague.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        var proposal = new { trainingSessionId = sessionId, candidateId, occurrenceIds = new[] { occurrenceId }, qualificationConfirmed = true };
        (await trainer.PostAsJsonAsync("/TrainerReplacement/propose", proposal)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        return (trainer, colleague, sessionId, occurrenceId);
    }

    private static async Task DeclineAsync(HttpClient colleague, Guid sessionId)
    {
        var invitationId = (await colleague.GetFromJsonAsync<JsonElement>("/TrainerReplacement"))
            .GetProperty("items")[0].GetProperty("slots")[0].GetProperty("invitationId").GetGuid();
        (await colleague.PostAsJsonAsync("/TrainerReplacement/answer", new { trainingSessionId = sessionId, invitationId, accept = false }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // Polls a session's status until it reads what is awaited or the delivery worker has had ample
    // time: the worker is a real background loop on a real timer, so a fixed wait would either be
    // flaky or slow. Answers the last status read, for the assertion to name.
    private static async Task<string?> StatusOnceSettledAsync(HttpClient trainer, Guid sessionId, string awaited)
    {
        string? status = null;

        for (var attempt = 0; attempt < 60 && status != awaited; attempt++)
        {
            if (attempt > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
            }

            status = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}"))
                .GetProperty("status").GetString();
        }

        return status;
    }

    // The settlement worker saves the session once its enrollment has closed. Waiting for that one
    // write keeps it from racing the version the test then sends.
    private static async Task UntilItsEnrollmentIsSettledAsync(HttpClient trainer, string url)
    {
        var settled = false;

        for (var attempt = 0; attempt < 40 && !settled; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250));
            settled = (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("enrollmentSettled").GetBoolean();
        }

        settled.Should().BeTrue("the settlement worker settles a session once its enrollment has closed");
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
