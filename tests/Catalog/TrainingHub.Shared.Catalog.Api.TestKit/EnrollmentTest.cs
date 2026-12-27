using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Api.Authorization;
using Xunit;
using static TrainingHub.Shared.Catalog.Api.TestKit.PublicPages;
using static TrainingHub.Shared.Catalog.Api.TestKit.SessionJourneys;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// A member enrolling in a published session, withdrawing, and the trainer reading who holds a
/// seat, over HTTP, on both hosts (ADR 0127).
/// </summary>
/// <remarks>
/// The rules are the domain's and each stack's orchestration is proven against a database in its
/// unit suite. What only this suite proves is the chain on a real host: the member policy letting a
/// member who offers no training through, the address read from Identity, the session and the
/// enrollment committing in one transaction on SQL Server, the filtered index, and the names read
/// from the accounts. It speaks JSON, for the reason <see cref="TrainingSessionTest{TFactory}"/>
/// gives.
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class EnrollmentTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IServiceScopeSource, IHttpClientSource, IClockSource
{
    /// <summary>AC-ENR-57. The last seat has one winner and the original seat moves only with it.</summary>
    [Fact]
    public async Task Transfer_RacingForTheLastSeat_NeverLosesBoth()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var source = await APublishedSessionOfAsync(trainer);
        var trainingId = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{source}"))
            .GetProperty("trainingId").GetGuid();
        var draft = await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId });
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var destination = await PublishSessionAsync(trainer, await draft.Content.ReadFromJsonAsync<Guid>(),
            new SessionPlan(PlanningDay.AddDays(1), "09:00:00", "12:00:00",
                today.AddDays(-1), "09:00:00", today.AddDays(20), "18:00:00", 1), onsiteCapacity: 1);

        var member = await AMemberCalledAsync("Ada", verified: true);
        var other = await AMemberCalledAsync("Grace", verified: true);
        var original = await (await EnrollAsync(member, source, "Onsite")).Content.ReadFromJsonAsync<Guid>();
        async Task<string?> ReadRevisionAsync()
        {
            var offers = await member.GetFromJsonAsync<JsonElement>($"/OfferedSession/trainings/{trainingId}");
            return offers.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == destination)
                .GetProperty("offerRevision").GetString();
        }

        async Task<HttpResponseMessage> TransferAsync(HttpClient client, string? reviewedOffer) =>
            await client.PostAsJsonAsync("/Enrollment", new
            {
                trainingSessionId = destination,
                seat = "Onsite",
                transferFromEnrollmentId = original,
                reviewedOffer,
                prerequisitesReference = await ReadPrerequisitesAsync(client, destination)
            });

        var previous = await ReadRevisionAsync();
        await ShouldBeRefusedWithAsync(await TransferAsync(other, previous), HttpStatusCode.BadRequest, "NotFound");
        var url = $"/TrainingSession/{destination}";
        var occurrence = (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("occurrences")[0].GetProperty("id").GetGuid();
        (await trainer.PostAsJsonAsync($"{url}/occurrences/{occurrence}/reschedule",
            new { day = Iso(PlanningDay.AddDays(2)), startsAt = "09:00:00", endsAt = "12:00:00", reason = "Planned" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(await TransferAsync(member, previous), HttpStatusCode.Conflict, "Enrollment.OfferChanged");

        var revision = await ReadRevisionAsync();
        var attempts = await Task.WhenAll(TransferAsync(member, revision), EnrollAsync(other, destination, "Onsite"));
        attempts.Count(response => response.StatusCode == HttpStatusCode.Created).Should().Be(1);
        var before = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{original}");
        if (attempts[0].StatusCode == HttpStatusCode.Created)
        {
            var replacement = await attempts[0].Content.ReadFromJsonAsync<Guid>();
            var after = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{replacement}");
            before.GetProperty("status").GetString().Should().Be("Withdrawn");
            before.GetProperty("outgoingTransferId").GetGuid().Should().Be(after.GetProperty("incomingTransferId").GetGuid());
            after.GetProperty("status").GetString().Should().Be("Confirmed");
            (await TransferAsync(member, revision)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        else
        {
            attempts[0].StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Conflict);
            before.GetProperty("status").GetString().Should().Be("Confirmed");
            before.GetProperty("isActive").GetBoolean().Should().BeTrue();
        }
    }

    /// <summary>Both hosts keep enrollment closed and the exception private until consent.</summary>
    [Fact]
    public async Task AfterClose_OnlyTheOwnerInvitesAndOnlyTheMemberAccepts()
    {
        var morning = PlanningDay.ToDateTime(new TimeOnly(8, 0));
        using var trip = Factory.Clock.TravelTo(new DateTimeOffset(
            morning, TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels").GetUtcOffset(morning)));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var other = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var session = await APublishedSessionOfAsync(trainer, "Late invitation", new SessionPlan(
            Day: PlanningDay, StartsAt: "08:10:00", EndsAt: "08:20:00",
            OpensOn: PlanningDay.AddDays(-1), OpensAt: "09:00:00",
            ClosesOn: PlanningDay, ClosesAt: "08:05:00", MinimumParticipants: 1));
        var member = await AMemberCalledAsync("Ada", verified: true);
        var seated = await AMemberCalledAsync("Alan", verified: true);
        (await EnrollAsync(seated, session, "Remote")).StatusCode.Should().Be(HttpStatusCode.Created);
        var memberId = (await member.GetFromJsonAsync<JsonElement>("/Auth/me")).GetProperty("id").GetGuid();
        var invitation = new { memberId, remote = true };
        var route = $"/TrainingSession/{session}/late-invitations";
        await AdvancePastCloseAsync(trainer, session, TimeSpan.FromMinutes(6));

        (await other.PostAsJsonAsync(route, invitation)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.PostAsJsonAsync(route, invitation)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await trainer.PostAsJsonAsync(route, invitation)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(await trainer.PostAsJsonAsync(route, invitation),
            HttpStatusCode.BadRequest, "TrainingSession.AlreadyInvited");
        await ShouldBeRefusedWithAsync(await EnrollAsync(member, session, "Remote"),
            HttpStatusCode.BadRequest, "TrainingSession.EnrollmentClosed");
        var path = $"/Enrollment/waiting/{session}";
        var offer = await member.GetFromJsonAsync<JsonElement>(path);
        offer.GetProperty("remote").GetBoolean().Should().BeTrue();
        offer.GetProperty("lateInvitation").GetBoolean().Should().BeTrue();
        await ShouldBeRefusedWithAsync(await other.GetAsync(path), HttpStatusCode.NotFound, "TrainingSession.EnrollmentClosed");
        var accept = $"{path}/{offer.GetProperty("id").GetGuid()}/accept";
        (await other.PostAsync(accept, null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await ShouldBeRefusedWithAsync(await member.PostAsync(accept, null), HttpStatusCode.Conflict, "Enrollment.OfferChanged");
        await ShouldBeRefusedWithAsync(await member.PostAsync($"{accept}?offerRevision=stale", null),
            HttpStatusCode.Conflict, "Enrollment.OfferChanged");
        var revision = offer.GetProperty("offerRevision").GetString();
        await ShouldBeRefusedWithAsync(await member.PostAsync($"{accept}?offerRevision={revision}", null),
            HttpStatusCode.BadRequest, "Enrollment.PrerequisitesNotConfirmed");
        var prerequisites = await ReadPrerequisitesAsync(member, session);
        (await member.PostAsync($"{accept}?offerRevision={revision}&prerequisitesReference={prerequisites}", null))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        await ShouldBeRefusedWithAsync(await member.GetAsync(path), HttpStatusCode.NotFound, "TrainingSession.EnrollmentClosed");
    }

    /// <summary>A request still waiting at the close can be read and left, then nothing can be joined.</summary>
    [Fact]
    public async Task WaitingAtTheClose_CanBeReadAndLeft()
    {
        var morning = PlanningDay.ToDateTime(new TimeOnly(8, 0));
        using var trip = Factory.Clock.TravelTo(new DateTimeOffset(
            morning, TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels").GetUtcOffset(morning)));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var session = await APublishedSessionOfAsync(trainer, "Waiting at the close", new SessionPlan(
            Day: PlanningDay, StartsAt: "08:10:00", EndsAt: "08:20:00",
            OpensOn: PlanningDay.AddDays(-1), OpensAt: "09:00:00",
            ClosesOn: PlanningDay, ClosesAt: "08:05:00", MinimumParticipants: 1), onsiteCapacity: 1);
        (await EnrollAsync(await AMemberCalledAsync("Alan", verified: true), session, "Onsite"))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        var waiting = await AMemberCalledAsync("Ada", verified: true);
        var path = $"/Enrollment/waiting/{session}";
        (await waiting.PostAsync(path, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await AdvancePastCloseAsync(trainer, session, TimeSpan.FromMinutes(6));

        var entry = await waiting.GetFromJsonAsync<JsonElement>(path);
        entry.GetProperty("lateInvitation").GetBoolean().Should().BeFalse();
        (await waiting.DeleteAsync($"{path}/{entry.GetProperty("id").GetGuid()}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(await waiting.GetAsync(path), HttpStatusCode.NotFound, "TrainingSession.EnrollmentClosed");
        await ShouldBeRefusedWithAsync(await waiting.PostAsync(path, null), HttpStatusCode.BadRequest, "TrainingSession.EnrollmentClosed");
    }

    /// <summary>The participant alone can leave a class under way. A stale second request is refused.</summary>
    [Fact]
    public async Task OnlyTheParticipantCanLeaveAnOngoingSession()
    {
        var morning = PlanningDay.ToDateTime(new TimeOnly(8, 0));
        using var trip = Factory.Clock.TravelTo(new DateTimeOffset(
            morning, TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels").GetUtcOffset(morning)));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var session = await APublishedSessionOfAsync(trainer, "Practical DDD", new SessionPlan(
            Day: PlanningDay, StartsAt: "08:10:00", EndsAt: "08:20:00",
            OpensOn: PlanningDay.AddDays(-1), OpensAt: "09:00:00",
            ClosesOn: PlanningDay, ClosesAt: "08:05:00", MinimumParticipants: 1));
        var member = await AMemberCalledAsync("Ada", verified: true);
        var enrollment = await (await EnrollAsync(member, session, "Remote")).Content.ReadFromJsonAsync<Guid>();
        var url = $"/Enrollment/{enrollment}";
        var leave = $"{url}/leave";
        await ShouldBeRefusedWithAsync(await member.PostAsync(leave, null), HttpStatusCode.BadRequest,
            "Enrollment.SessionNotStarted");

        await AdvancePastCloseAsync(trainer, session, TimeSpan.FromMinutes(12));
        (await trainer.PostAsync(leave, null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.GetFromJsonAsync<JsonElement>(url)).GetProperty("canLeave").GetBoolean().Should().BeTrue();
        (await member.PostAsync(leave, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(await member.PostAsync(leave, null), HttpStatusCode.Conflict, "Enrollment.NotActive");
        var detail = await member.GetFromJsonAsync<JsonElement>(url);
        detail.GetProperty("status").GetString().Should().Be("Left");
        detail.GetProperty("leftAt").GetDateTimeOffset().Should().BeOnOrBefore(Factory.Clock.GetUtcNow());
        detail.GetProperty("isActive").GetBoolean().Should().BeFalse();
    }

    /// <summary>The participant alone can read their printable evidence after teaching is confirmed.</summary>
    [Fact]
    public async Task OnlyTheParticipantCanReadTheirStatement()
    {
        var morning = PlanningDay.ToDateTime(new TimeOnly(8, 0));
        using var trip = Factory.Clock.TravelTo(new DateTimeOffset(
            morning, TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels").GetUtcOffset(morning)));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var session = await APublishedSessionOfAsync(trainer, "Practical DDD", new SessionPlan(
            Day: PlanningDay, StartsAt: "08:10:00", EndsAt: "08:20:00",
            OpensOn: PlanningDay.AddDays(-1), OpensAt: "09:00:00",
            ClosesOn: PlanningDay, ClosesAt: "08:05:00", MinimumParticipants: 1));
        var member = await AMemberCalledAsync("Ada", verified: true);
        var enrollment = await (await EnrollAsync(member, session, "Remote")).Content.ReadFromJsonAsync<Guid>();
        var url = $"/Enrollment/{enrollment}";
        var detail = await member.GetFromJsonAsync<JsonElement>(url);
        var day = detail.GetProperty("session").GetProperty("occurrences")[0].GetProperty("id").GetGuid();
        var sheet = $"/Attendance/{session}/occurrences/{day}";

        await AdvancePastCloseAsync(trainer, session, TimeSpan.FromMinutes(25));
        (await trainer.PutAsync(sheet, content: null)).EnsureSuccessStatusCode();
        (await trainer.PutAsJsonAsync($"{sheet}/marks/{enrollment}", new { mark = "Present" })).EnsureSuccessStatusCode();
        (await trainer.PostAsync($"{sheet}/close", content: null)).EnsureSuccessStatusCode();

        (await trainer.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var requestedAt = Factory.Clock.GetUtcNow();
        var updated = await member.GetFromJsonAsync<JsonElement>(url);
        detail.GetProperty("participation").GetProperty("pending").GetInt32().Should().Be(1);
        var summary = updated.GetProperty("participation");
        summary.GetProperty("present").GetInt32().Should().Be(1);
        summary.EnumerateObject().Select(field => field.Name).Should().BeEquivalentTo(
            "present", "late", "absent", "unknown", "undelivered", "pending", "onBreak", "interrupted",
            "attendedMinutes", "madeUp");
        summary.GetProperty("madeUp").GetInt32().Should().Be(0);
        summary.GetProperty("attendedMinutes").ValueKind.Should().Be(JsonValueKind.Null);
        var statement = updated.GetProperty("statement");
        statement.GetProperty("participantName").GetString().Should().StartWith("Ada ");
        statement.GetProperty("trainingTitle").GetString().Should().Be("Practical DDD");
        statement.GetProperty("revision").GetString().Should().NotBeNullOrWhiteSpace();
        statement.GetProperty("issuedAt").GetDateTimeOffset().Should().BeOnOrAfter(requestedAt).And.BeOnOrBefore(Factory.Clock.GetUtcNow());
        var attested = statement.GetProperty("occurrences").EnumerateArray().Should().ContainSingle().Subject;
        attested.GetProperty("mark").GetString().Should().Be("Present");
        attested.EnumerateObject().Select(field => field.Name).Should().BeEquivalentTo("startsAt", "mark", "attendedMinutes");
        attested.GetProperty("attendedMinutes").ValueKind.Should().Be(JsonValueKind.Null);
        var listed = (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine")).GetProperty("items")[0];
        (listed.TryGetProperty("participation", out var counts) && counts.ValueKind != JsonValueKind.Null).Should().BeFalse();
        (listed.TryGetProperty("statement", out var copy) && copy.ValueKind != JsonValueKind.Null).Should().BeFalse();
    }

    /// <summary>
    /// A member enrolls, reads the enrollment and their list, the trainer reads them on the roster,
    /// and a second enrollment in the same session is a conflict.
    /// </summary>
    [Fact]
    public async Task AMember_Enrolls_AndTheTrainerReadsThemOnTheRoster()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(trainer);
        var member = await AMemberCalledAsync("Ada", verified: true);

        var enrolled = await EnrollAsync(member, sessionId, "Remote");

        enrolled.StatusCode.Should().Be(HttpStatusCode.Created);
        var enrollmentId = await enrolled.Content.ReadFromJsonAsync<Guid>();
        enrolled.Headers.Location!.AbsolutePath.Should().Be($"/Enrollment/{enrollmentId}");
        var enrollment = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        enrollment.GetProperty("status").GetString().Should().Be("Confirmed");
        enrollment.GetProperty("isActive").GetBoolean().Should().BeTrue();
        enrollment.GetProperty("seat").GetString().Should().Be("Remote");
        enrollment.GetProperty("agreedPrice").GetProperty("amountIncludingVat").GetDecimal().Should().Be(544.5m);
        (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
            .GetProperty("totalCount").GetInt32().Should().Be(1);

        var roster = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}/enrollments");
        roster.GetProperty("items").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("firstname").GetString().Should().Be("Ada");

        await ShouldBeRefusedWithAsync(
            await EnrollAsync(member, sessionId, "Onsite"), HttpStatusCode.Conflict, "Enrollment.AlreadyEnrolled");
    }

    /// <summary>Two different streets in the same city still require an explicit choice on both hosts.</summary>
    [Fact]
    public async Task ShortTrip_RequiresAcknowledgmentBeforeTakingTheSeat()
    {
        var morning = await APublishedSessionOfAsync(await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory));
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var afternoon = await APublishedSessionOfAsync(await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory),
            "Advanced design", new SessionPlan(PlanningDay, "12:15:00", "15:00:00",
                today.AddDays(-1), "09:00:00", today.AddDays(20), "18:00:00", 2), street: "Another street 2");
        var member = await AMemberCalledAsync("Ada", verified: true);
        (await EnrollAsync(member, morning, "Onsite")).StatusCode.Should().Be(HttpStatusCode.Created);

        var response = await EnrollAsync(member, afternoon, "Onsite");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var warning = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("domainErrors")[0];
        warning.GetProperty("errorCode").GetString().Should().Be("TrainingSession.TravelWarning");
        warning.GetProperty("errorMessage").GetString().Should().Contain("15/60 min").And.NotContain("Another street");
        (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine")).GetProperty("totalCount").GetInt32().Should().Be(1);
        var accepted = await member.PostAsJsonAsync("/Enrollment", new
        {
            trainingSessionId = afternoon,
            seat = "Onsite",
            travelAcknowledgment = warning.GetProperty("acknowledgment").GetString(),
            prerequisitesReference = await ReadPrerequisitesAsync(member, afternoon)
        });
        accepted.StatusCode.Should().Be(HttpStatusCode.Created);

        var calendar = (await member.GetFromJsonAsync<JsonElement>("/PersonalCalendar")).GetProperty("items").EnumerateArray().ToArray();
        calendar.Should().HaveCount(2).And.OnlyContain(item =>
            item.GetProperty("shortTrip").GetBoolean() && !item.GetProperty("overlaps").GetBoolean());
    }

    /// <summary>
    /// AC-USR-10. A trainer who holds a seat elsewhere adds no class at that time to their published
    /// session and moves none onto it. A class that starts when the other ends is accepted.
    /// </summary>
    [Fact]
    public async Task ATrainer_NeverPutsAPublishedClassOnTheHoursTheyAttend()
    {
        var attended = await APublishedSessionOfAsync(await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var taught = await APublishedAfternoonOfAsync(trainer);
        (await EnrollAsync(trainer, attended, "Remote")).StatusCode.Should().Be(HttpStatusCode.Created);
        var url = $"/TrainingSession/{taught}";
        var version = await trainer.GetETagAsync(url);
        var classId = (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("occurrences")[0].GetProperty("id").GetGuid();
        var overlapping = Slot("11:00:00", "12:30:00");
        var touching = Slot("08:00:00", "09:00:00");

        var planning = await trainer.PostAsJsonAsync($"{url}/occurrences", overlapping);
        var selection = await trainer.PostAsJsonAsync($"{url}/occurrences/batch", new { occurrences = new[] { touching, overlapping } });
        var move = await trainer.PutWithIfMatchAsync($"{url}/occurrences/{classId}", overlapping, version);

        await ShouldBeRefusedWithAsync(planning, HttpStatusCode.BadRequest, "TrainingSession.CommitmentConflict");
        selection.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var conflict = (await selection.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("domainErrors").EnumerateArray()
            .Should().ContainSingle().Which;
        conflict.GetProperty("errorCode").GetString().Should().Be("TrainingSession.CommitmentConflict");
        conflict.GetProperty("itemIndex").GetInt32().Should().Be(1);
        await ShouldBeRefusedWithAsync(move, HttpStatusCode.BadRequest, "TrainingSession.CommitmentConflict");
        (await trainer.GetETagAsync(url)).Should().Be(version, "a refusal writes nothing");
        (await trainer.PutWithIfMatchAsync($"{url}/occurrences/{classId}", Slot("12:00:00", "15:00:00"), version))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await trainer.PostAsJsonAsync($"{url}/occurrences", touching)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static Task<Guid> APublishedAfternoonOfAsync(HttpClient trainer)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        return APublishedSessionOfAsync(trainer, "An afternoon training", new SessionPlan(PlanningDay, "13:00:00", "16:00:00",
            today.AddDays(-1), "09:00:00", today.AddDays(20), "18:00:00", 2));
    }

    private static object Slot(string startsAt, string endsAt) => new { day = Iso(PlanningDay), startsAt, endsAt };

    /// <summary>Two sessions contend for one member even when they have separate trainers and seats.</summary>
    [Fact]
    public async Task ConcurrentEnrollments_CommitOnlyOneOverlappingSeat()
    {
        var first = await APublishedSessionOfAsync(await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory));
        var second = await APublishedSessionOfAsync(await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory));
        var member = await AMemberCalledAsync("Ada", verified: true);

        var attempts = await Task.WhenAll(EnrollAsync(member, first, "Remote"), EnrollAsync(member, second, "Onsite"));

        attempts.Count(response => response.StatusCode == HttpStatusCode.Created).Should().Be(1);
        await ShouldBeRefusedWithAsync(attempts.Single(response => response.StatusCode != HttpStatusCode.Created),
            HttpStatusCode.BadRequest, "TrainingSession.CommitmentConflict");
        (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine")).GetProperty("totalCount").GetInt32().Should().Be(1);
    }

    /// <summary>An offer remains private and available after a conflicting acceptance fails.</summary>
    [Fact]
    public async Task WaitingList_RechecksCommitmentsOnlyAtAcceptance()
    {
        var first = await APublishedSessionOfAsync(await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory));
        var second = await APublishedSessionOfAsync(await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory), onsiteCapacity: 2);
        var member = await AMemberCalledAsync("Ada", verified: true);
        var seated = await AMemberCalledAsync("Alan", verified: true);
        var other = await AMemberCalledAsync("Grace", verified: true);
        var original = await (await EnrollAsync(member, first, "Remote")).Content.ReadFromJsonAsync<Guid>();
        var held = await (await EnrollAsync(seated, second, "Onsite")).Content.ReadFromJsonAsync<Guid>();
        (await EnrollAsync(other, second, "Onsite")).StatusCode.Should().Be(HttpStatusCode.Created);
        var path = $"/Enrollment/waiting/{second}";
        (await member.PostAsync(path, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await seated.PostAsync($"/Enrollment/{held}/withdraw", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var offer = await member.GetFromJsonAsync<JsonElement>(path);
        var accept = $"{path}/{offer.GetProperty("id").GetGuid()}/accept"
            + $"?prerequisitesReference={await ReadPrerequisitesAsync(member, second)}";

        await ShouldBeRefusedWithAsync(await member.PostAsync(accept, null),
            HttpStatusCode.BadRequest, "TrainingSession.CommitmentConflict");

        (await member.GetFromJsonAsync<JsonElement>(path)).GetProperty("expiresAt").GetDateTimeOffset()
            .Should().Be(offer.GetProperty("expiresAt").GetDateTimeOffset());
        (await member.PostAsync($"/Enrollment/{original}/withdraw", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.PostAsync(accept, null)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    /// <summary>
    /// Anybody reads a training's offered sessions without signing in — never the room's address nor
    /// how to get in — and a seat taken is a seat less; a member then reads the session and the
    /// training's title on their own enrollment (ADR 0128).
    /// </summary>
    [Fact]
    public async Task AVisitor_ReadsTheOffer_AndAMember_ReadsWhatTheyEnrolledIn()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(trainer);
        var trainingId = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}"))
            .GetProperty("trainingId").GetGuid();
        var visitor = Factory.CreateClient();

        var offer = await visitor.GetAsync($"/OfferedSession/trainings/{trainingId}");

        offer.StatusCode.Should().Be(HttpStatusCode.OK);
        var offered = (await offer.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        offered.GetProperty("id").GetGuid().Should().Be(sessionId);
        offered.GetProperty("onsiteSeatsLeft").GetInt32().Should().Be(12);
        offered.GetProperty("city").GetString().Should().Be("Brussels");
        offered.TryGetProperty("street", out _).Should().BeFalse("the street is for whoever holds a seat");
        offered.TryGetProperty("remoteRoom", out _).Should().BeFalse("the room's address is for whoever holds a seat");

        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var enrollmentId = await (await EnrollAsync(member, sessionId, "Onsite")).Content.ReadFromJsonAsync<Guid>();

        (await visitor.GetFromJsonAsync<JsonElement>($"/OfferedSession/trainings/{trainingId}"))
            .GetProperty("items")[0].GetProperty("onsiteSeatsLeft").GetInt32().Should().Be(11);
        var session = (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}")).GetProperty("session");
        session.GetProperty("trainingId").GetGuid().Should().Be(trainingId);
        session.GetProperty("trainingTitle").GetString().Should().Be("A training to enroll in");
        session.GetProperty("status").GetString().Should().Be("Published");
        session.GetProperty("occurrences").GetArrayLength().Should().Be(1);
        var access = session.GetProperty("access");
        access.GetProperty("street").GetString().Should().Be("Rue de la Loi 16",
            "a seat in the room reads where to go (ADR 0138)");
        (access.TryGetProperty("remoteUrl", out var remoteUrl) && remoteUrl.ValueKind != JsonValueKind.Null)
            .Should().BeFalse("a seat in the room has no use for the remote room");
    }

    /// <summary>
    /// An enrollment keeps the title its training carried when the seat was taken (ADR 0185): a
    /// rename shows beside it, whoever enrolls next keeps the new title, a training withdrawn from
    /// the catalog reads as off the offer, a deleted one leaves the kept title alone, and the
    /// trainer's roster never carries it.
    /// </summary>
    [Fact]
    public async Task AnEnrollment_KeepsTheTitleItWasTakenUnder_WhateverBecomesOfTheTraining()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(trainer);
        var trainingId = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}"))
            .GetProperty("trainingId").GetGuid();
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var enrollmentId = await (await EnrollAsync(member, sessionId, "Onsite")).Content.ReadFromJsonAsync<Guid>();

        var taken = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        taken.GetProperty("agreedTitle").GetString().Should().Be("A training to enroll in");
        taken.GetProperty("session").GetProperty("trainingTitle").GetString().Should().Be("A training to enroll in");
        taken.GetProperty("session").GetProperty("trainingIsOnOffer").GetBoolean().Should().BeTrue();

        // The longest title the Catalog accepts. What an enrollment keeps is bounded in Scheduling,
        // apart from the Catalog's own rule, and the two have to agree for a title to be kept whole.
        var renamed = "A training renamed since ".PadRight(100, '.');
        var version = await trainer.GetETagAsync($"/Training/{trainingId}");
        (await trainer.PutWithIfMatchAsync($"/Training/{trainingId}", TrainingRequests.ValidEdition(renamed), version))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var afterTheRename = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        afterTheRename.GetProperty("agreedTitle").GetString().Should().Be("A training to enroll in");
        afterTheRename.GetProperty("session").GetProperty("trainingTitle").GetString().Should().Be(renamed);
        var newcomer = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        (await EnrollAsync(newcomer, sessionId, "Remote")).StatusCode.Should().Be(HttpStatusCode.Created);
        (await newcomer.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("agreedTitle").GetString().Should().Be(renamed);
        (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}/enrollments"))
            .GetRawText().Should().NotContain("agreedTitle", "the title a member enrolled under is theirs alone to read");

        (await trainer.PostAsync($"/Training/{trainingId}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var offTheOffer = (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}")).GetProperty("session");
        offTheOffer.GetProperty("trainingTitle").GetString().Should().Be(renamed);
        offTheOffer.GetProperty("trainingIsOnOffer").GetBoolean().Should().BeFalse();

        (await trainer.DeleteAsync($"/Training/{trainingId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var kept = (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        kept.GetProperty("agreedTitle").GetString().Should().Be("A training to enroll in");
        var session = kept.GetProperty("session");
        (session.TryGetProperty("trainingTitle", out var presentTitle) && presentTitle.ValueKind != JsonValueKind.Null)
            .Should().BeFalse("a deleted training has no title left to read");
        session.GetProperty("trainingIsOnOffer").GetBoolean().Should().BeFalse();
    }

    /// <summary>
    /// AC-ENR-70 to 73. A member reads the prerequisites and declares them before the seat is taken;
    /// a text that changed meanwhile is a conflict, and a later change leaves the record alone.
    /// </summary>
    [Fact]
    public async Task ThePrerequisites_AreDeclaredBeforeASeatIsTaken_AndKeptAsTheyWereRead()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(trainer);
        var trainingId = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}"))
            .GetProperty("trainingId").GetGuid();
        var member = await AMemberCalledAsync("Ada", verified: true);
        var prerequisites = $"/Enrollment/prerequisites/{sessionId}";
        Task<HttpResponseMessage> DeclareAsync(string? reference)
            => member.PostAsJsonAsync("/Enrollment",
                new { trainingSessionId = sessionId, seat = "Onsite", prerequisitesReference = reference });
        async Task RestateAsync(string text)
        {
            var edition = TrainingRequests.ValidEdition("A training to enroll in", text);
            var version = await trainer.GetETagAsync($"/Training/{trainingId}");
            (await trainer.PutWithIfMatchAsync($"/Training/{trainingId}", edition, version))
                .StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await Factory.CreateClient().GetAsync(prerequisites)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await member.GetAsync($"/Enrollment/prerequisites/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var draft = await ASessionOfAsync(trainer, "A training still being planned");
        (await member.GetAsync($"/Enrollment/prerequisites/{draft}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var first = await member.GetFromJsonAsync<JsonElement>(prerequisites);
        first.GetProperty("text").GetString().Should().Be("Basic programming knowledge required");

        await ShouldBeRefusedWithAsync(await DeclareAsync(null),
            HttpStatusCode.BadRequest, "Enrollment.PrerequisitesNotConfirmed");
        await RestateAsync("Basic SQL");
        await ShouldBeRefusedWithAsync(await DeclareAsync(first.GetProperty("reference").GetString()),
            HttpStatusCode.Conflict, "Enrollment.PrerequisitesChanged");
        (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}/enrollments"))
            .GetProperty("items").EnumerateArray().Should().BeEmpty();

        var second = await member.GetFromJsonAsync<JsonElement>(prerequisites);
        second.GetProperty("text").GetString().Should().Be("Basic SQL");
        var enrolled = await DeclareAsync(second.GetProperty("reference").GetString());
        enrolled.StatusCode.Should().Be(HttpStatusCode.Created);
        var enrollmentId = await enrolled.Content.ReadFromJsonAsync<Guid>();
        await RestateAsync("Advanced SQL");

        var read = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        var listed = (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine")).GetProperty("items")[0];
        foreach (var item in new[] { read, listed })
        {
            item.GetProperty("confirmedPrerequisites").GetString().Should().Be("Basic SQL");
            item.GetProperty("prerequisitesConfirmedAt").GetDateTimeOffset()
                .Should().Be(item.GetProperty("enrolledAt").GetDateTimeOffset());
        }

        (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}/enrollments"))
            .GetRawText().Should().NotContain("Basic SQL", "a declaration is its participant's alone to read");
    }

    /// <summary>
    /// The session's own trainer, a member whose address is not verified, a seat the domain does
    /// not know and a draft are each refused, and nobody signed in is not let in at all.
    /// </summary>
    [Fact]
    public async Task AnEnrollment_IsRefused_ForEachReasonTheModelGives()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(trainer);
        var draftId = await ASessionOfAsync(trainer, "A training still being planned");
        var unverified = await AMemberCalledAsync("Alan", verified: false);
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);

        await ShouldBeRefusedWithAsync(
            await EnrollAsync(trainer, sessionId, "Onsite"), HttpStatusCode.BadRequest, "Enrollment.OwnSession");
        await ShouldBeRefusedWithAsync(
            await EnrollAsync(unverified, sessionId, "Onsite"), HttpStatusCode.BadRequest, "Enrollment.UnverifiedParticipant");
        await ShouldBeRefusedWithAsync(
            await EnrollAsync(member, sessionId, "Balcony"), HttpStatusCode.BadRequest, "TrainingSession.UnknownSeat");
        (await EnrollAsync(member, draftId, "Onsite")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await EnrollAsync(Factory.CreateClient(), sessionId, "Onsite")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}/enrollments"))
            .GetProperty("items").EnumerateArray().Should().BeEmpty();
    }

    /// <summary>
    /// A member withdraws and the seat leaves the roster; a second withdrawal is a conflict, and
    /// somebody else's enrollment, like somebody else's roster, is not found.
    /// </summary>
    [Fact]
    public async Task AMember_Withdraws_AndNobodyElseReachesTheirEnrollment()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(trainer);
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var stranger = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var enrollmentId = await (await EnrollAsync(member, sessionId, "Onsite")).Content.ReadFromJsonAsync<Guid>();

        (await stranger.GetAsync($"/Enrollment/{enrollmentId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await stranger.PostAsync($"/Enrollment/{enrollmentId}/withdraw", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await stranger.GetAsync($"/TrainingSession/{sessionId}/enrollments"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await member.PostAsync($"/Enrollment/{enrollmentId}/withdraw", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}"))
            .GetProperty("status").GetString().Should().Be("Withdrawn");
        (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}/enrollments"))
            .GetProperty("items").EnumerateArray().Should().BeEmpty();
        await ShouldBeRefusedWithAsync(
            await member.PostAsync($"/Enrollment/{enrollmentId}/withdraw", content: null),
            HttpStatusCode.Conflict,
            "Enrollment.NotActive");
    }

    /// <summary>Both reads require a trainer and exclude administrators, even with a trainer profile.</summary>
    [Fact]
    public async Task ParticipantHistoryRequiresATrainerWithoutAdministrativeAccess()
    {
        const string root = "/ParticipantHistory/participants";
        var search = $"{root}?firstname=Ada&lastname=Lovelace";
        var history = $"{root}/{Guid.NewGuid()}/history";
        var visitor = Factory.CreateClient();
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var trainer = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();
        (await AuthHelper.RegisterTrainerAsync(trainer, request)).EnsureSuccessStatusCode();
        var trainerId = (await trainer.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        (await administrator.PostAsJsonAsync($"/Administration/trainers/{trainerId}/suspend",
            new { reason = "Review pending" })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        foreach (var address in new[] { search, history })
        {
            (await visitor.GetAsync(address)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await member.GetAsync(address)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await administrator.GetAsync(address)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            using var response = await trainer.GetAsync(address);
            response.StatusCode.Should().Be(HttpStatusCode.OK, "a suspended trainer keeps read access");
            response.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("totalCount").GetInt32().Should().Be(0);
        }

        // Grant the role through Identity, then sign in again to obtain both claims.
        using var scope = Factory.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        var user = await users.FindByNameAsync(request.Username);
        (await users.AddToRoleAsync(user!, IdentityRoles.Administrator)).Succeeded.Should().BeTrue();
        trainer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", await AuthHelper.LoginAsync(trainer, request.Username, request.Password));

        (await trainer.GetAsync(search)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await trainer.GetAsync(history)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>A trainer reads a colleague's refusal and its explanation without gaining access to the session.</summary>
    [Fact]
    public async Task AnotherTrainerReadsTheRefusalMotiveAndExplanationInParticipantHistory()
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var author = await owner.GetFromJsonAsync<JsonElement>("/Auth/me");
        var sessionId = await APublishedSessionOfAsync(owner);
        var member = await AMemberCalledAsync("Ada", verified: true);
        var participant = await member.GetFromJsonAsync<JsonElement>("/Auth/me");
        var lastname = participant.GetProperty("lastname").GetString()!;
        using var enrolled = await EnrollAsync(member, sessionId, "Remote");
        enrolled.StatusCode.Should().Be(HttpStatusCode.Created);
        var enrollmentId = await enrolled.Content.ReadFromJsonAsync<Guid>();
        const string explanation = "Repeatedly shared private workshop materials.";
        using var refused = await owner.PostAsJsonAsync(
            $"/TrainingSession/{sessionId}/enrollments/{enrollmentId}/refuse", new { motive = "Other", explanation });
        refused.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var reader = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        const string root = "/ParticipantHistory/participants";
        var matches = await reader.GetFromJsonAsync<JsonElement>(
            $"{root}?firstname=Ada&lastname={Uri.EscapeDataString(lastname)}");
        var person = matches.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        var history = $"{root}/{person.GetProperty("participantId").GetGuid()}/history";
        using var response = await reader.GetAsync(history);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();
        page.GetProperty("totalCount").GetInt32().Should().Be(1);
        var entry = page.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        entry.GetProperty("refusalMotive").GetString().Should().Be("Other");
        entry.GetProperty("refusalExplanation").GetString().Should().Be(explanation);
        entry.GetProperty("trainingTitle").GetString().Should().Be("A training to enroll in");
        entry.GetProperty("trainerFirstname").GetString().Should().Be(author.GetProperty("firstname").GetString());
        entry.GetProperty("trainerLastname").GetString().Should().Be(author.GetProperty("lastname").GetString());
        entry.GetProperty("participantFirstname").GetString().Should().Be("Ada");
        entry.GetProperty("participantLastname").GetString().Should().Be(lastname);
        entry.GetProperty("isProvisional").GetBoolean().Should().BeFalse();
        entry.GetProperty("motives").EnumerateArray().Should().BeEmpty();
        (entry.TryGetProperty("score", out var score) && score.ValueKind != JsonValueKind.Null).Should().BeFalse();
        (entry.TryGetProperty("comment", out var comment) && comment.ValueKind != JsonValueKind.Null).Should().BeFalse();
        entry.TryGetProperty("mark", out _).Should().BeFalse();
        entry.TryGetProperty("observations", out _).Should().BeFalse();
        entry.TryGetProperty("note", out _).Should().BeFalse();
        (await reader.GetAsync($"/TrainingSession/{sessionId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.GetAsync(history)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>A former participant remains searchable without exposing their enrollment or implying a refusal.</summary>
    [Fact]
    public async Task WithdrawalKeepsTheParticipantSearchableWithoutGeneratingARefusal()
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(owner);
        var member = await AMemberCalledAsync("Ada", verified: true);
        var enrollmentId = await (await EnrollAsync(member, sessionId, "Remote")).Content.ReadFromJsonAsync<Guid>();
        var roster = await owner.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}/enrollments");
        var lastname = Uri.EscapeDataString(roster.GetProperty("items")[0].GetProperty("lastname").GetString()!);
        (await member.PostAsync($"/Enrollment/{enrollmentId}/withdraw", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var reader = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        const string root = "/ParticipantHistory/participants";
        var matches = await reader.GetFromJsonAsync<JsonElement>($"{root}?firstname=Ada&lastname={lastname}");
        var person = matches.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        var participantId = person.GetProperty("participantId").GetGuid();
        using var history = await reader.GetAsync($"{root}/{participantId}/history");

        history.StatusCode.Should().Be(HttpStatusCode.OK);
        history.Headers.CacheControl!.NoStore.Should().BeTrue();
        (await history.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("totalCount").GetInt32().Should().Be(0);
    }

    /// <summary>The last withdrawal leaves the session available and the enrollment history intact.</summary>
    [Fact]
    public async Task AfterTheLastWithdrawal_TheSessionCannotBeUnpublishedOrDiscarded()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(trainer);
        var url = $"/TrainingSession/{sessionId}";
        var before = await trainer.GetFromJsonAsync<JsonElement>(url);
        before.GetProperty("enrollmentHasBegun").GetBoolean().Should().BeFalse();
        before.TryGetProperty("hasEverHadAnEnrollment", out _).Should().BeFalse();
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var enrollmentId = await (await EnrollAsync(member, sessionId, "Onsite")).Content.ReadFromJsonAsync<Guid>();
        (await member.PostAsync($"/Enrollment/{enrollmentId}/withdraw", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var after = await trainer.GetFromJsonAsync<JsonElement>(url);
        after.GetProperty("enrollmentHasBegun").GetBoolean().Should().BeTrue();
        after.GetProperty("onsiteSeatsTaken").GetInt32().Should().Be(0);
        await ShouldBeRefusedWithAsync(await trainer.PostAsync($"{url}/unpublish", content: null),
            HttpStatusCode.BadRequest, "TrainingSession.EnrollmentHasBegun");
        await ShouldBeRefusedWithAsync(await trainer.DeleteAsync(url), HttpStatusCode.Conflict, "TrainingSession.NotDraft");

        var history = (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        history.GetProperty("id").GetGuid().Should().Be(enrollmentId);
        history.GetProperty("trainingSessionId").GetGuid().Should().Be(sessionId);
        history.GetProperty("status").GetString().Should().Be("Withdrawn");
        history.GetProperty("session").GetProperty("status").GetString().Should().Be("Published");

        var another = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        (await EnrollAsync(another, sessionId, "Onsite")).StatusCode.Should().Be(HttpStatusCode.Created);
        (await trainer.PostAsJsonAsync($"{url}/cancel", new { cause = "TrainerUnavailable" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var withdrawn = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        withdrawn.GetProperty("status").GetString().Should().Be("Withdrawn");
        withdrawn.GetProperty("session").GetProperty("status").GetString().Should().Be("Canceled");
        withdrawn.GetProperty("fullRefundDue").GetDecimal()
            .Should().Be(544.50m, "the withdrawal settled it, and the cancellation changes nothing");
    }

    /// <summary>
    /// FIN-26, FIN-29. The member reads the amount and the deadline before confirming. Past the deadline the refund
    /// they were promised refuses the withdrawal, and the seat goes only once they agree to lose it.
    /// </summary>
    [Fact]
    public async Task ARefundNoLongerDue_RefusesTheWithdrawal_UntilTheMemberAgrees()
    {
        var deadline = BrusselsMorning(PlanningDay).AddDays(-7);
        using var trip = Factory.Clock.TravelTo(deadline.AddHours(-2));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(trainer, "Practical DDD", RefundPlan(PlanningDay));
        var early = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var late = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var earlyUrl = $"/Enrollment/{await (await EnrollAsync(early, sessionId, "Remote")).Content.ReadFromJsonAsync<Guid>()}";
        var lateUrl = $"/Enrollment/{await (await EnrollAsync(late, sessionId, "Remote")).Content.ReadFromJsonAsync<Guid>()}";

        var announced = (await early.GetFromJsonAsync<JsonElement>(earlyUrl)).GetProperty("withdrawalRefund");
        announced.GetProperty("amountDue").GetDecimal().Should().Be(544.50m);
        announced.GetProperty("deadline").GetDateTimeOffset().Should().Be(deadline);
        announced.GetProperty("lostByTransfer").GetBoolean().Should().BeFalse();
        (await late.PostAsync($"{earlyUrl}/withdraw?refundExpected=true", content: null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await early.PostAsync($"{earlyUrl}/withdraw?refundExpected=true", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await early.GetFromJsonAsync<JsonElement>(earlyUrl)).GetProperty("fullRefundDue").GetDecimal().Should().Be(544.50m);

        Factory.Clock.Advance(TimeSpan.FromHours(3));
        await ShouldBeRefusedWithAsync(await late.PostAsync($"{lateUrl}/withdraw?refundExpected=true", content: null),
            HttpStatusCode.Conflict, "Enrollment.RefundNoLongerDue");
        var kept = await late.GetFromJsonAsync<JsonElement>(lateUrl);
        kept.GetProperty("status").GetString().Should().Be("Confirmed");
        (kept.GetProperty("withdrawalRefund").TryGetProperty("amountDue", out var lost) && lost.ValueKind != JsonValueKind.Null)
            .Should().BeFalse("the deadline has passed");

        (await late.PostAsync($"{lateUrl}/withdraw", content: null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var withdrawn = await late.GetFromJsonAsync<JsonElement>(lateUrl);
        withdrawn.GetProperty("status").GetString().Should().Be("Withdrawn");
        (withdrawn.TryGetProperty("fullRefundDue", out var amount) && amount.ValueKind != JsonValueKind.Null).Should().BeFalse();
    }

    /// <summary>
    /// FIN-28, FIN-29. Past the refund deadline a member who still counts on their refund cannot change session,
    /// until they agree to lose it. The seat they then hold says why it is no longer refunded.
    /// </summary>
    [Fact]
    public async Task ARefundNoLongerKept_RefusesTheTransfer_UntilTheMemberAgrees()
    {
        using var trip = Factory.Clock.TravelTo(BrusselsMorning(PlanningDay).AddDays(-7).AddHours(-2));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var source = await APublishedSessionOfAsync(trainer, "Practical DDD", RefundPlan(PlanningDay));
        var trainingId = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{source}")).GetProperty("trainingId").GetGuid();
        var draft = await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId });
        var destination = await PublishSessionAsync(
            trainer, await draft.Content.ReadFromJsonAsync<Guid>(), RefundPlan(PlanningDay.AddDays(30)), onsiteCapacity: 5);
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var original = await (await EnrollAsync(member, source, "Remote")).Content.ReadFromJsonAsync<Guid>();
        var offers = await member.GetFromJsonAsync<JsonElement>($"/OfferedSession/trainings/{trainingId}");
        var reviewedOffer = offers.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("id").GetGuid() == destination).GetProperty("offerRevision").GetString();
        async Task<HttpResponseMessage> TransferAsync(bool refundExpected) => await member.PostAsJsonAsync("/Enrollment", new
        {
            trainingSessionId = destination,
            seat = "Remote",
            transferFromEnrollmentId = original,
            reviewedOffer,
            refundExpected,
            prerequisitesReference = await ReadPrerequisitesAsync(member, destination)
        });

        Factory.Clock.Advance(TimeSpan.FromHours(3));
        await ShouldBeRefusedWithAsync(await TransferAsync(refundExpected: true), HttpStatusCode.Conflict, "Enrollment.RefundNoLongerDue");
        (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{original}")).GetProperty("status").GetString().Should().Be("Confirmed");

        var accepted = await TransferAsync(refundExpected: false);
        accepted.StatusCode.Should().Be(HttpStatusCode.Created);
        var held = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{await accepted.Content.ReadFromJsonAsync<Guid>()}");
        held.GetProperty("withdrawalRefund").GetProperty("lostByTransfer").GetBoolean().Should().BeTrue();
    }

    /// <summary>FIN-26. A free session announces no refund, by itself and in the member's list.</summary>
    [Fact]
    public async Task AFreeSession_AnnouncesNoRefund()
    {
        using var trip = Factory.Clock.TravelTo(BrusselsMorning(PlanningDay).AddDays(-9));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(
            trainer, "A free workshop", RefundPlan(PlanningDay) with { AmountExcludingVat = 0m });
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var enrollmentId = await (await EnrollAsync(member, sessionId, "Remote")).Content.ReadFromJsonAsync<Guid>();

        var single = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        var listed = (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle().Which;

        foreach (var read in new[] { single, listed })
        {
            (read.TryGetProperty("withdrawalRefund", out var refund) && refund.ValueKind != JsonValueKind.Null).Should().BeFalse();
        }
    }

    private static DateTimeOffset BrusselsMorning(DateOnly day)
    {
        var morning = day.ToDateTime(new TimeOnly(9, 0));

        return new DateTimeOffset(morning, TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels").GetUtcOffset(morning));
    }

    // Open for enrollment around the refund deadline, a week before PlanningDay.
    private static SessionPlan RefundPlan(DateOnly day) => new(
        Day: day, StartsAt: "09:00:00", EndsAt: "12:00:00",
        OpensOn: PlanningDay.AddDays(-14), OpensAt: "09:00:00",
        ClosesOn: PlanningDay.AddDays(-1), ClosesAt: "18:00:00", MinimumParticipants: 1);

    /// <summary>
    /// A member whose session is canceled reads their enrollment canceled with it, and when: the
    /// instant the session itself reads (ADR 0135). Until then the enrollment says no such instant.
    /// </summary>
    [Fact]
    public async Task AMember_ReadsWhenTheirEnrollmentWasCanceledWithItsSession()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(trainer);
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var enrollmentId = await (await EnrollAsync(member, sessionId, "Onsite")).Content.ReadFromJsonAsync<Guid>();
        var confirmed = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        (confirmed.TryGetProperty("canceledAt", out var notYet) && notYet.ValueKind != JsonValueKind.Null)
            .Should().BeFalse("its session still stands");
        (confirmed.TryGetProperty("fullRefundDue", out var amount) && amount.ValueKind != JsonValueKind.Null)
            .Should().BeFalse();

        (await trainer.PostAsJsonAsync($"/TrainingSession/{sessionId}/cancel", new { cause = "TrainerUnavailable" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var canceled = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        canceled.GetProperty("status").GetString().Should().Be("Canceled");
        var session = await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}");
        canceled.GetProperty("canceledAt").GetDateTimeOffset()
            .Should().Be(session.GetProperty("cancellation").GetProperty("canceledAt").GetDateTimeOffset());
        var listed = (await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
        listed.GetProperty("canceledAt").GetDateTimeOffset().Should().Be(canceled.GetProperty("canceledAt").GetDateTimeOffset());
        foreach (var item in new[] { canceled, listed })
        {
            item.GetProperty("fullRefundDue").GetDecimal().Should().Be(544.50m);
            item.GetRawText().Should().NotContain("outcome").And.NotContain("attendanceMark");
        }
    }

    /// <summary>
    /// A member changes the seat they hold for one day and reads it back: the day's seat, the
    /// change kept, both ways in, and the trainer reads the day's counts and the roster. A seat the
    /// domain does not know is refused, a day the session does not have and somebody else's
    /// enrollment are not found, and a withdrawn enrollment is a conflict (ADR 0142).
    /// </summary>
    [Fact]
    public async Task AMember_ChangesTheirSeatForADay_AndReadsItBack()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(trainer);
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var stranger = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var enrollmentId = await (await EnrollAsync(member, sessionId, "Onsite")).Content.ReadFromJsonAsync<Guid>();
        var day = (await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}"))
            .GetProperty("session").GetProperty("occurrences")[0];
        var dayId = day.GetProperty("id").GetGuid();
        day.GetProperty("seat").GetString().Should().Be("Onsite");
        day.GetProperty("seatChangesUntil").GetDateTimeOffset()
            .Should().Be(day.GetProperty("startsAt").GetDateTimeOffset().AddHours(-48));

        (await ChangeSeatAsync(stranger, enrollmentId, dayId, "Onsite")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ChangeSeatAsync(Factory.CreateClient(), enrollmentId, dayId, "Remote"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ChangeSeatAsync(member, enrollmentId, Guid.NewGuid(), "Onsite")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await ShouldBeRefusedWithAsync(
            await ChangeSeatAsync(member, enrollmentId, dayId, "Balcony"),
            HttpStatusCode.BadRequest,
            "TrainingSession.UnknownSeat");

        (await ChangeSeatAsync(member, enrollmentId, dayId, "Remote")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var sessionUrl = $"/TrainingSession/{sessionId}";
        var version = await trainer.GetETagAsync(sessionUrl);
        (await ChangeSeatAsync(member, enrollmentId, dayId, "Remote")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.GetETagAsync(sessionUrl)).Should().Be(version, "a repeat leaves the trainer's copy current");

        var enrollment = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        enrollment.GetProperty("seat").GetString().Should().Be("Onsite", "the seat enrolled in is kept");
        var change = enrollment.GetProperty("seatChanges").EnumerateArray().Should().ContainSingle().Which;
        change.GetProperty("trainingOccurrenceId").GetGuid().Should().Be(dayId);
        change.GetProperty("previousSeat").GetString().Should().Be("Onsite");
        change.GetProperty("newSeat").GetString().Should().Be("Remote");
        var session = enrollment.GetProperty("session");
        session.GetProperty("occurrences")[0].GetProperty("seat").GetString().Should().Be("Remote");
        session.GetProperty("access").GetProperty("remoteUrl").GetString()
            .Should().Be("https://meet.example.com/enrollment", "the day is followed remotely now");
        var counted = (await trainer.GetFromJsonAsync<JsonElement>(sessionUrl)).GetProperty("occurrences")[0];
        counted.GetProperty("onsiteSeatsTaken").GetInt32().Should().Be(0);
        counted.GetProperty("remoteSeatsTaken").GetInt32().Should().Be(1);
        var changedSeat = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}/enrollments"))
            .GetProperty("items")[0].GetProperty("changedSeats").EnumerateArray().Should().ContainSingle().Which;
        changedSeat.GetProperty("trainingOccurrenceId").GetGuid().Should().Be(dayId);
        changedSeat.GetProperty("seat").GetString().Should().Be("Remote");

        (await member.PostAsync($"/Enrollment/{enrollmentId}/withdraw", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        foreach (var seat in new[] { "Remote", "Onsite" })
        {
            await ShouldBeRefusedWithAsync(
                await ChangeSeatAsync(member, enrollmentId, dayId, seat),
                HttpStatusCode.Conflict,
                "Enrollment.NotActive");
        }
    }

    /// <summary>
    /// SES-17, SES-19, SES-20. After an enrollment the room may grow and the remote room may change,
    /// but the room never falls below the seats taken and the place stays.
    /// </summary>
    [Fact]
    public async Task AfterAnEnrollment_TheRoomGrowsAndTheRemoteRoomChanges_AndThePlaceStays()
    {
        const string room = "https://meet.example.com/room-2";
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var session = await APublishedSessionOfAsync(trainer, onsiteCapacity: 2);
        foreach (var name in new[] { "Ada", "Grace" })
        {
            var member = await AMemberCalledAsync(name, verified: true);
            (await EnrollAsync(member, session, "Onsite")).StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var url = $"/TrainingSession/{session}";
        static object Delivery(int seats, string street = "Rue de la Loi 16") => new
        {
            mode = "Hybrid",
            place = new { street, postalCode = "1000", city = "Brussels" },
            onsiteCapacity = seats,
            remoteRoom = new { url = room, instructions = "Join five minutes early." }
        };

        var before = await trainer.GetETagAsync(url);
        var changed = await trainer.PutWithIfMatchAsync($"{url}/delivery", Delivery(seats: 20), before);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        var version = changed.Headers.ETag!.ToString();
        version.Should().NotBe(before);

        await ShouldBeRefusedWithAsync(await trainer.PutWithIfMatchAsync($"{url}/delivery", Delivery(seats: 1), version),
            HttpStatusCode.BadRequest, "TrainingSession.CapacityBelowOccupancy");
        await ShouldBeRefusedWithAsync(await trainer.PutWithIfMatchAsync($"{url}/delivery", Delivery(20, "Rue Neuve 1"), version),
            HttpStatusCode.BadRequest, "TrainingSession.DeliveryFrozen");

        (await trainer.GetETagAsync(url)).Should().Be(version, "a refusal writes nothing");
        var delivery = (await trainer.GetFromJsonAsync<JsonElement>(url)).GetProperty("delivery");
        delivery.GetProperty("onsiteCapacity").GetInt32().Should().Be(20);
        delivery.GetProperty("place").GetProperty("street").GetString().Should().Be("Rue de la Loi 16");
        delivery.GetProperty("remoteRoom").GetProperty("url").GetString().Should().Be(room);
        delivery.GetProperty("remoteRoom").GetProperty("instructions").GetString().Should().Be("Join five minutes early.");
    }

    // A member registered under a first name, signed in, and verified only if asked: the unverified
    // one is the caller the enrollment refuses.
    private async Task<HttpClient> AMemberCalledAsync(string firstname, bool verified)
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest(firstname);
        (await AuthHelper.RegisterAsync(client, request)).EnsureSuccessStatusCode();

        if (verified)
        {
            await AuthHelper.MarkEmailVerifiedAsync(Factory, request.Username);
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", await AuthHelper.LoginAsync(client, request.Username, request.Password));

        return client;
    }

    private static Task<HttpResponseMessage> ChangeSeatAsync(HttpClient member, Guid enrollmentId, Guid trainingOccurrenceId, string seat)
        => member.PutAsJsonAsync($"/Enrollment/{enrollmentId}/occurrences/{trainingOccurrenceId}/seat", new { seat });

    private static async Task ShouldBeRefusedWithAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        response.StatusCode.Should().Be(status);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("domainErrors").EnumerateArray()
            .Select(error => error.GetProperty("errorCode").GetString())
            .Should().Contain(errorCode);
    }

    /// <summary>A trainer alone may free a seat. A member can contact them without reading the reason.</summary>
    [Fact]
    public async Task RefusalIsPrivateAndPreventsAnotherEnrollmentInTheSession()
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var other = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var sessionId = await APublishedSessionOfAsync(owner);
        var member = await AMemberCalledAsync("Ada", verified: true);
        var enrollmentId = await (await EnrollAsync(member, sessionId, "Onsite")).Content.ReadFromJsonAsync<Guid>();
        var roster = $"/TrainingSession/{sessionId}/enrollments";
        var route = $"{roster}/{enrollmentId}/refuse";
        var trainerId = (await owner.GetFromJsonAsync<JsonElement>("/Trainer/me")).GetProperty("id").GetGuid();
        (await WaitForProfileStatusAsync(Factory.CreateClient(), trainerId, HttpStatusCode.OK)).Should().Be(
            HttpStatusCode.OK, "the refused participant is linked to this page while it exists (ADR 0208)");
        var request = new { motive = "Other", explanation = "Confidential decision" };

        (await owner.GetFromJsonAsync<JsonElement>(roster)).GetProperty("items")[0]
            .GetProperty("canRefuse").GetBoolean().Should().BeTrue();
        (await other.PostAsJsonAsync(route, request)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.PostAsJsonAsync(route, request)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await ShouldBeRefusedWithAsync(await owner.PostAsJsonAsync(route, new { motive = "Other" }),
            HttpStatusCode.BadRequest, "Enrollment.InvalidExplanation");

        (await owner.PostAsJsonAsync(route, request)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await owner.GetFromJsonAsync<JsonElement>(roster)).GetProperty("items").EnumerateArray().Should().BeEmpty();
        await ShouldBeRefusedWithAsync(await owner.PostAsJsonAsync(route, request),
            HttpStatusCode.Conflict, "Enrollment.NotActive");
        await ShouldBeRefusedWithAsync(await EnrollAsync(member, sessionId, "Remote"),
            HttpStatusCode.BadRequest, "Enrollment.RefusedByTheTrainer");

        var mine = await member.GetFromJsonAsync<JsonElement>("/Enrollment/mine");
        var detail = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollmentId}");
        foreach (var item in new[] { detail, mine.GetProperty("items")[0] })
        {
            item.GetProperty("status").GetString().Should().Be("Refused");
            item.GetProperty("isActive").GetBoolean().Should().BeFalse();
            item.GetProperty("refusedByTrainerId").GetGuid().Should().Be(trainerId);
            item.GetProperty("refusedAt").GetDateTimeOffset().Should().NotBe(default);
            item.GetProperty("agreedPrice").GetProperty("amountIncludingVat").GetDecimal().Should().Be(544.5m);
            item.GetProperty("fullRefundDue").GetDecimal().Should().Be(544.50m);
            item.GetRawText().Should().NotContain("Confidential decision").And.NotContain("refusalMotive");
        }
    }

    /// <summary>Both hosts keep an invitation private, protect the last place and enroll its recipient once.</summary>
    [Fact]
    public async Task TheWaitingList_ReservesTheReleasedSeatForItsRecipient()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var id = await APublishedSessionOfAsync(trainer, onsiteCapacity: 2);
        var path = $"/Enrollment/waiting/{id}";
        var seated = await AMemberCalledAsync("Ada", verified: true);
        var other = await AMemberCalledAsync("Grace", verified: true);
        var waiting = await AMemberCalledAsync("Alan", verified: true);
        var stranger = await AMemberCalledAsync("Edgar", verified: true);
        await ShouldBeRefusedWithAsync(await waiting.PostAsync(path, null), HttpStatusCode.BadRequest, "TrainingSession.RoomAvailable");
        var enrollment = await (await EnrollAsync(seated, id, "Onsite")).Content.ReadFromJsonAsync<Guid>();
        (await EnrollAsync(other, id, "Onsite")).StatusCode.Should().Be(HttpStatusCode.Created);
        (await EnrollAsync(waiting, id, "Onsite")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await waiting.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await waiting.PostAsync(path, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var entry = await waiting.GetFromJsonAsync<JsonElement>(path);
        var offerId = entry.GetProperty("id").GetGuid();
        (await stranger.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await stranger.DeleteAsync($"{path}/{offerId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await seated.PostAsync($"/Enrollment/{enrollment}/withdraw", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var offer = await waiting.GetFromJsonAsync<JsonElement>(path);
        offer.GetProperty("expiresAt").GetDateTimeOffset().Should().BeAfter(DateTimeOffset.UtcNow);
        offer.GetProperty("amountIncludingVat").GetDecimal().Should().Be(544.5m);
        offer.TryGetProperty("access", out _).Should().BeFalse();
        var trainingId = entry.GetProperty("trainingId").GetGuid();
        (await stranger.GetFromJsonAsync<JsonElement>($"/OfferedSession/trainings/{trainingId}"))
            .GetProperty("items")[0].GetProperty("onsiteSeatsLeft").GetInt32().Should().Be(0);
        var accept = $"{path}/{offerId}/accept";
        (await stranger.PostAsync(accept, null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await EnrollAsync(stranger, id, "Onsite")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await ShouldBeRefusedWithAsync(await waiting.PostAsync(accept, null),
            HttpStatusCode.BadRequest, "Enrollment.PrerequisitesNotConfirmed");
        accept += $"?prerequisitesReference={await ReadPrerequisitesAsync(waiting, id)}";
        (await waiting.PostAsync(accept, null)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await waiting.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await waiting.PostAsync(accept, null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await waiting.GetFromJsonAsync<JsonElement>("/Enrollment/mine"))
            .GetProperty("items").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("agreedTitle").GetString()
            .Should().Be("A training to enroll in", "a seat taken from an offer keeps its training's title too (ENR-49)");
    }

    /// <summary>
    /// AC-WAI-09. A released seat is held for the first waiting member for three days, then for the second,
    /// and is open to everybody once the second declines.
    /// </summary>
    [Fact]
    public async Task TheWaitingList_HoldsAReleasedSeatThreeDaysForEachMemberInTurn()
    {
        var morning = PlanningDay.ToDateTime(new TimeOnly(8, 0));
        using var trip = Factory.Clock.TravelTo(new DateTimeOffset(
            morning, TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels").GetUtcOffset(morning)));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var session = await APublishedSessionOfAsync(trainer, "Three days to decide", new SessionPlan(
            Day: PlanningDay.AddDays(14), StartsAt: "09:00:00", EndsAt: "12:00:00",
            OpensOn: PlanningDay.AddDays(-1), OpensAt: "09:00:00",
            ClosesOn: PlanningDay.AddDays(10), ClosesAt: "18:00:00", MinimumParticipants: 1), onsiteCapacity: 1);
        var path = $"/Enrollment/waiting/{session}";
        var seated = await AMemberCalledAsync("Ada", verified: true);
        var zoe = await AMemberCalledAsync("Zoe", verified: true);
        var marc = await AMemberCalledAsync("Marc", verified: true);
        var stranger = await AMemberCalledAsync("Edgar", verified: true);
        var enrollment = await (await EnrollAsync(seated, session, "Onsite")).Content.ReadFromJsonAsync<Guid>();
        (await zoe.PostAsync(path, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await marc.PostAsync(path, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var before = Factory.Clock.GetUtcNow();
        (await seated.PostAsync($"/Enrollment/{enrollment}/withdraw", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var firstDeadline = await DeadlineAsync(zoe);
        firstDeadline.Should().BeOnOrAfter(before.AddDays(3)).And.BeOnOrBefore(Factory.Clock.GetUtcNow().AddDays(3));

        Factory.Clock.Advance(TimeSpan.FromDays(3) - TimeSpan.FromHours(1));
        (await DeadlineAsync(zoe)).Should().Be(firstDeadline);
        (await DeadlineAsync(marc)).Should().BeNull("the seat is still held for the member before him");
        (await EnrollAsync(stranger, session, "Onsite")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        Factory.Clock.Advance(TimeSpan.FromHours(2));
        (await zoe.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // The clock jumps, but the worker that offers the seat to the next member polls on a real timer.
        DateTimeOffset? secondDeadline = null;
        for (var attempt = 0; attempt < 40 && secondDeadline is null; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250));
            secondDeadline = await DeadlineAsync(marc);
        }

        secondDeadline.Should().BeAfter(firstDeadline.Value.AddDays(3)).And.BeOnOrBefore(Factory.Clock.GetUtcNow().AddDays(3));
        (await EnrollAsync(stranger, session, "Onsite")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var offer = (await marc.GetFromJsonAsync<JsonElement>(path)).GetProperty("id").GetGuid();
        (await marc.DeleteAsync($"{path}/{offer}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await EnrollAsync(stranger, session, "Onsite")).StatusCode.Should().Be(HttpStatusCode.Created);

        async Task<DateTimeOffset?> DeadlineAsync(HttpClient member)
        {
            var expiresAt = (await member.GetFromJsonAsync<JsonElement>(path)).GetProperty("expiresAt");
            return expiresAt.ValueKind == JsonValueKind.Null ? null : expiresAt.GetDateTimeOffset();
        }
    }

    /// <summary>
    /// AC-WAI-07, AC-WAI-08. Ten days before the next session opens, its only seat is held for the member who asked
    /// first in the previous one. She declines, and the next member has until the opening to accept the terms he read.
    /// Meanwhile the trainer cannot move the opening, and a class held elsewhere asks for a new review. Whoever has no
    /// request reads why none can be made. A request outlives its canceled session and can be given up.
    /// </summary>
    [Fact]
    public async Task TheWaitingList_IsServedBeforeTheNextSessionOpens()
    {
        var morning = PlanningDay.ToDateTime(new TimeOnly(8, 0));
        using var trip = Factory.Clock.TravelTo(new DateTimeOffset(
            morning, TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels").GetUtcOffset(morning)));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var full = await APublishedSessionOfAsync(trainer, "Served before everybody", new SessionPlan(
            Day: PlanningDay.AddDays(21), StartsAt: "09:00:00", EndsAt: "12:00:00",
            OpensOn: PlanningDay.AddDays(-1), OpensAt: "09:00:00",
            ClosesOn: PlanningDay.AddDays(18), ClosesAt: "18:00:00", MinimumParticipants: 1), onsiteCapacity: 1);
        (await EnrollAsync(await AMemberCalledAsync("Ada", verified: true), full, "Onsite")).StatusCode.Should().Be(HttpStatusCode.Created);
        var zoe = await AMemberCalledAsync("Zoe", verified: true);
        var marc = await AMemberCalledAsync("Marc", verified: true);
        var paul = await AMemberCalledAsync("Paul", verified: true);
        var stranger = await AMemberCalledAsync("Edgar", verified: true);
        var earlier = $"/Enrollment/waiting/{full}";
        foreach (var member in new[] { zoe, marc, paul })
        {
            (await member.PostAsync(earlier, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        var training = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{full}")).GetProperty("trainingId").GetGuid();
        var created = await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId = training });
        var draft = await created.Content.ReadFromJsonAsync<Guid>();
        await ShouldNameNothingAsync(await zoe.GetAsync($"/Enrollment/waiting/{draft}"));
        await ShouldNameNothingAsync(await zoe.GetAsync($"/Enrollment/waiting/{Guid.NewGuid()}"));
        var next = await PublishSessionAsync(trainer, draft, new SessionPlan(
            Day: PlanningDay.AddDays(42), StartsAt: "09:00:00", EndsAt: "12:00:00",
            OpensOn: PlanningDay.AddDays(15), OpensAt: "09:00:00",
            ClosesOn: PlanningDay.AddDays(35), ClosesAt: "18:00:00", MinimumParticipants: 1), onsiteCapacity: 1);
        var opening = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{next}"))
            .GetProperty("enrollmentOpensAt").GetDateTimeOffset();
        var priority = $"/Enrollment/priority/{training}";
        var path = $"/Enrollment/waiting/{next}";

        // Fifteen days before, she only reads the request that ranks her.
        var asked = await zoe.GetFromJsonAsync<JsonElement>(priority);
        asked.GetProperty("trainingSessionId").GetGuid().Should().Be(full);
        asked.GetProperty("expiresAt").ValueKind.Should().Be(JsonValueKind.Null);
        asked.GetProperty("priorityUntil").ValueKind.Should().Be(JsonValueKind.Null);
        (await stranger.GetAsync(priority)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(await zoe.GetAsync(path), HttpStatusCode.NotFound, "TrainingSession.EnrollmentNotOpen");

        Factory.Clock.Advance(opening.AddDays(-10).AddMinutes(1) - Factory.Clock.GetUtcNow());
        var held = await HeldAsync(zoe);
        held.GetProperty("expiresAt").GetDateTimeOffset().Should().BeCloseTo(opening.AddDays(-3), TimeSpan.FromMinutes(5));
        held.GetProperty("opensToEverybodyAt").GetDateTimeOffset().Should().Be(opening);
        await ShouldBeRefusedWithAsync(await marc.GetAsync(path), HttpStatusCode.NotFound, "TrainingSession.EnrollmentNotOpen");
        (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{next}")).GetProperty("prioritySeatsHeld").GetInt32().Should().Be(1);
        await ShouldBeRefusedWithAsync(await trainer.PostAsync($"/TrainingSession/{next}/unpublish", null),
            HttpStatusCode.BadRequest, "TrainingSession.SeatsHeldForPriority");
        await ShouldBeRefusedWithAsync(await trainer.PutWithIfMatchAsync($"/TrainingSession/{next}/enrollment-period", new
        {
            opensOn = Iso(PlanningDay.AddDays(16)),
            opensAt = "09:00:00",
            closesOn = Iso(PlanningDay.AddDays(35)),
            closesAt = "18:00:00"
        }, await trainer.GetETagAsync($"/TrainingSession/{next}")), HttpStatusCode.BadRequest, "TrainingSession.SeatsHeldForPriority");
        await ShouldBeRefusedWithAsync(await EnrollAsync(stranger, next, "Onsite"), HttpStatusCode.BadRequest, "TrainingSession.EnrollmentNotOpen");

        var offer = $"{path}/{held.GetProperty("id").GetGuid()}";
        (await stranger.PostAsync($"{offer}/accept", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await stranger.DeleteAsync(offer)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await zoe.DeleteAsync(offer)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await zoe.GetAsync(priority)).StatusCode.Should().Be(HttpStatusCode.NoContent, "declining ends her priority");
        (await zoe.GetAsync(earlier)).StatusCode.Should().Be(HttpStatusCode.NotFound, "and her place in the first list with it");

        held = await HeldAsync(marc);
        held.GetProperty("expiresAt").GetDateTimeOffset().Should().Be(opening);
        var accept = $"{path}/{held.GetProperty("id").GetGuid()}/accept?prerequisitesReference={await ReadPrerequisitesAsync(marc, next)}";
        await ShouldBeRefusedWithAsync(await marc.PostAsync(accept, null), HttpStatusCode.Conflict, "Enrollment.OfferChanged");
        var day = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{next}")).GetProperty("occurrences")[0];
        (await trainer.PostAsJsonAsync("/TrainerReplacement/venue", new
        {
            trainingSessionId = next,
            occurrenceId = day.GetProperty("id").GetGuid(),
            expectedStart = day.GetProperty("startsAt").GetDateTimeOffset(),
            place = new { venueName = "The Annex", street = "Rue Haute 5", postalCode = "1000", city = "Brussels" },
            onsiteCapacity = 1,
            reason = "Burst pipe."
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await ShouldBeRefusedWithAsync(await marc.PostAsync($"{accept}&offerRevision={held.GetProperty("offerRevision").GetString()}", null),
            HttpStatusCode.Conflict, "Enrollment.OfferChanged");
        held = await HeldAsync(marc);
        held.GetProperty("occurrences")[0].GetProperty("movedToVenue").GetString().Should().Be("The Annex");
        held.GetProperty("occurrences")[0].GetProperty("movedToCity").GetString().Should().Be("Brussels");
        (await marc.PostAsync($"{accept}&offerRevision={held.GetProperty("offerRevision").GetString()}", null))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await marc.GetAsync(priority)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{next}")).GetProperty("prioritySeatsHeld").GetInt32().Should().Be(0);

        (await trainer.PostAsJsonAsync($"/TrainingSession/{full}/cancel", new { cause = "TrainerUnavailable" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var kept = await paul.GetFromJsonAsync<JsonElement>(earlier);
        var firstClass = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{full}")).GetProperty("occurrences")[0];
        kept.GetProperty("priorityUntil").GetDateTimeOffset()
            .Should().Be(firstClass.GetProperty("startsAt").GetDateTimeOffset().ToUniversalTime().AddMonths(12));
        (await paul.GetFromJsonAsync<JsonElement>(priority)).GetProperty("priorityUntil").GetDateTimeOffset()
            .Should().Be(kept.GetProperty("priorityUntil").GetDateTimeOffset());
        await ShouldBeRefusedWithAsync(await zoe.GetAsync(earlier), HttpStatusCode.NotFound, "TrainingSession.EnrollmentClosed");
        (await paul.DeleteAsync($"{earlier}/{kept.GetProperty("id").GetGuid()}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await paul.GetAsync(priority)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        static async Task ShouldNameNothingAsync(HttpResponseMessage response)
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await response.Content.ReadAsStringAsync()).Should().NotContain("TrainingSession.");
        }

        // The clock jumps, but the worker that holds the seats polls on a real timer.
        async Task<JsonElement> HeldAsync(HttpClient member)
        {
            for (var attempt = 0; attempt < 40; attempt++)
            {
                if (await member.GetAsync(path) is { StatusCode: HttpStatusCode.OK } response)
                {
                    return await response.Content.ReadFromJsonAsync<JsonElement>();
                }

                await Task.Delay(TimeSpan.FromMilliseconds(250));
            }

            throw new InvalidOperationException("No seat was held in time.");
        }
    }

    /// <summary>
    /// AC-WAI-12. Zoé waits for two full sessions of a training and declines the seat one of them offers. Nothing is left
    /// of her request in the other. She asks there again, and the next free seat goes to the member who asked after her
    /// first request and before the new one.
    /// </summary>
    [Fact]
    public async Task TheWaitingList_EndsEveryRequestOfWhoeverDeclinesASeat()
    {
        var morning = PlanningDay.ToDateTime(new TimeOnly(8, 0));
        using var trip = Factory.Clock.TravelTo(new DateTimeOffset(
            morning, TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels").GetUtcOffset(morning)));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        static SessionPlan PlanFor(int day) => new(
            Day: PlanningDay.AddDays(day), StartsAt: "09:00:00", EndsAt: "12:00:00",
            OpensOn: PlanningDay.AddDays(-1), OpensAt: "09:00:00",
            ClosesOn: PlanningDay.AddDays(18), ClosesAt: "18:00:00", MinimumParticipants: 1);
        var first = await APublishedSessionOfAsync(trainer, "One answer for every list", PlanFor(21), onsiteCapacity: 1);
        var training = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{first}")).GetProperty("trainingId").GetGuid();
        var created = await trainer.PostAsJsonAsync("/TrainingSession", new { trainingId = training });
        var second = await PublishSessionAsync(trainer, await created.Content.ReadFromJsonAsync<Guid>(), PlanFor(42), onsiteCapacity: 1);
        var ada = await AMemberCalledAsync("Ada", verified: true);
        var grace = await AMemberCalledAsync("Grace", verified: true);
        var zoe = await AMemberCalledAsync("Zoe", verified: true);
        var marc = await AMemberCalledAsync("Marc", verified: true);
        var seatOfAda = await (await EnrollAsync(ada, first, "Onsite")).Content.ReadFromJsonAsync<Guid>();
        var seatOfGrace = await (await EnrollAsync(grace, second, "Onsite")).Content.ReadFromJsonAsync<Guid>();
        var (path, other) = ($"/Enrollment/waiting/{first}", $"/Enrollment/waiting/{second}");
        foreach (var (member, list) in new[] { (zoe, path), (zoe, other), (marc, other) })
        {
            (await member.PostAsync(list, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        (await ada.PostAsync($"/Enrollment/{seatOfAda}/withdraw", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var offer = await zoe.GetFromJsonAsync<JsonElement>(path);
        offer.GetProperty("expiresAt").ValueKind.Should().Be(JsonValueKind.String);
        (await zoe.GetAsync(other)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await zoe.DeleteAsync($"{path}/{offer.GetProperty("id").GetGuid()}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await zoe.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await zoe.GetAsync(other)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await zoe.GetAsync($"/Enrollment/priority/{training}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await marc.GetAsync(other)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await zoe.PostAsync(other, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await grace.PostAsync($"/Enrollment/{seatOfGrace}/withdraw", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await marc.GetFromJsonAsync<JsonElement>(other)).GetProperty("expiresAt").ValueKind.Should().Be(JsonValueKind.String);
        (await zoe.GetFromJsonAsync<JsonElement>(other)).GetProperty("expiresAt").ValueKind.Should().Be(JsonValueKind.Null);
    }

    /// <summary>A declaration warns the assigned trainer without exposing its administrative review.</summary>
    [Fact]
    public async Task OnlyAdministrationReviewsAnAbsence()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var other = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var session = await APublishedSessionOfAsync(trainer);
        var member = await AMemberCalledAsync("Ada", verified: true);
        var enrollment = await (await EnrollAsync(member, session, "Remote")).Content.ReadFromJsonAsync<Guid>();
        var detail = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollment}");
        var day = detail.GetProperty("session").GetProperty("occurrences")[0].GetProperty("id").GetGuid();
        var declaration = $"/Enrollment/{enrollment}/occurrences/{day}/absence";
        var reports = $"/Attendance/{session}/occurrences/{day}/absences";
        var review = $"/Administration/attendance/sessions/{session}/occurrences/{day}/enrollments/{enrollment}/absence";
        const string pending = "/Administration/attendance/absences";
        var request = new { requestJustification = true };

        (await other.PutAsJsonAsync(declaration, request)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.PutAsJsonAsync(declaration, request)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await other.GetAsync(reports)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await trainer.GetAsync(pending)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var visible = (await trainer.GetFromJsonAsync<JsonElement>(reports)).GetProperty("items")[0];
        visible.GetProperty("absenceStatus").GetString().Should().Be("Reported");
        visible.GetProperty("canReview").GetBoolean().Should().BeFalse();

        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var item = (await administrator.GetFromJsonAsync<JsonElement>(pending)).GetProperty("items")[0];
        item.GetProperty("enrollmentId").GetGuid().Should().Be(enrollment);
        var decision = new { accepted = true, reportedAt = item.GetProperty("reportedAt").GetDateTimeOffset() };
        (await member.PostAsJsonAsync(review, decision)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await trainer.PostAsJsonAsync(review, decision)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await administrator.PostAsJsonAsync(review, decision)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var updated = await member.GetFromJsonAsync<JsonElement>($"/Enrollment/{enrollment}");
        updated.GetProperty("session").GetProperty("occurrences")[0].GetProperty("absenceStatus").GetString().Should().Be("Accepted");
        (await trainer.GetFromJsonAsync<JsonElement>(reports)).GetProperty("items")[0].GetProperty("absenceStatus").GetString().Should().Be("Reported");
        (await member.DeleteAsync(declaration)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await trainer.GetFromJsonAsync<JsonElement>(reports)).GetProperty("items").GetArrayLength().Should().Be(0);
    }

    // The clock jumps, but settlement polls on a real timer. Wait for its row version
    // change before inviting a participant or leaving the session.
    private async Task AdvancePastCloseAsync(HttpClient trainer, Guid session, TimeSpan duration)
    {
        Factory.Clock.Advance(duration);
        var settled = false;
        for (var attempt = 0; attempt < 40 && !settled; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250));
            settled = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{session}"))
                .GetProperty("enrollmentSettled").GetBoolean();
        }

        settled.Should().BeTrue("the settlement worker must finish its write before the next request");
    }

    /// <summary>Only the holder may reply and only the trainer reads the totals.</summary>
    [Fact]
    public async Task Reconfirmation_ProtectsTheReplyAndTheCounts()
    {
        var morning = PlanningDay.ToDateTime(new TimeOnly(8, 0));
        using var trip = Factory.Clock.TravelTo(new DateTimeOffset(
            morning, TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels").GetUtcOffset(morning)));
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var session = await APublishedSessionOfAsync(trainer, "Practical DDD", new SessionPlan(
            Day: PlanningDay, StartsAt: "08:10:00", EndsAt: "08:20:00",
            OpensOn: PlanningDay.AddDays(-1), OpensAt: "09:00:00",
            ClosesOn: PlanningDay, ClosesAt: "08:05:00", MinimumParticipants: 1));
        var member = await AMemberCalledAsync("Ada", verified: true);
        var enrollment = await (await EnrollAsync(member, session, "Remote")).Content.ReadFromJsonAsync<Guid>();
        var url = $"/Enrollment/{enrollment}";
        var detail = await member.GetFromJsonAsync<JsonElement>(url);
        detail.TryGetProperty("reconfirmedCount", out _).Should().BeFalse();
        var revision = detail.GetProperty("reconfirmationScheduleId").GetGuid();
        var reply = $"{url}/reconfirm?firstScheduleId={revision}";
        (await member.PostAsync($"{url}/reconfirm", null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await trainer.PostAsync(reply, null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await ShouldBeRefusedWithAsync(await member.PostAsync($"{url}/reconfirm?firstScheduleId={Guid.NewGuid()}", null),
            HttpStatusCode.Conflict, "Enrollment.ReconfirmationUnavailable");
        var roster = $"/TrainingSession/{session}";
        (await trainer.GetFromJsonAsync<JsonElement>(roster)).GetProperty("pendingCount").GetInt32().Should().Be(1);
        (await member.PostAsync(reply, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.PostAsync(reply, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var counts = await trainer.GetFromJsonAsync<JsonElement>(roster);
        counts.GetProperty("reconfirmedCount").GetInt32().Should().Be(1);
        counts.GetProperty("pendingCount").GetInt32().Should().Be(0);
        (await member.GetFromJsonAsync<JsonElement>(url)).GetProperty("status").GetString().Should().Be("Confirmed");
    }
}
