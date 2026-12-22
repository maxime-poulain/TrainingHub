using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// Closing rooms over HTTP, on both hosts: who may, what each answer says, and what a closed room refuses to
/// the trainer who asks for it (ADR 0205).
/// </summary>
/// <remarks>It speaks JSON, for the reason the training-session assertions give (ADR 0109).</remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class RoomClosureTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IServiceScopeSource, IHttpClientSource, IClockSource, IMailboxSource
{
    private const string Url = "/Administration/room-closures";
    private static readonly DateOnly Day = SessionJourneys.PlanningDay;

    /// <summary>
    /// SES-30 to SES-33, NOT-51. A closure lists the class booked in its room, tells its trainer, refuses the next
    /// booking and stops refusing once lifted.
    /// </summary>
    [Fact]
    public async Task AClosedRoom_ShowsItsBookings_AndRefusesNewOnesUntilReopened()
    {
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);
        var account = AuthHelper.CreateUniqueRegisterRequest();
        var trainer = Factory.CreateClient();
        (await AuthHelper.RegisterTrainerAsync(trainer, account)).StatusCode.Should().Be(HttpStatusCode.Created);
        await AuthHelper.MarkEmailVerifiedAsync(Factory, account.Username);
        var sessionId = await SessionJourneys.APublishedSessionOfAsync(trainer);
        await MoveToAsync(trainer, sessionId, "BRU-1", HttpStatusCode.NoContent);

        var created = await administrator.PostAsJsonAsync(Url, Closing(["bru-1", "BRU-2"]));

        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = await created.Content.ReadFromJsonAsync<Guid>();
        created.Headers.Location!.AbsolutePath.Should().Be($"{Url}/{id}");
        var closure = await administrator.GetFromJsonAsync<JsonElement>(created.Headers.Location);
        closure.GetProperty("rooms").EnumerateArray().Select(room => room.GetString()).Should().Equal("BRU-1", "BRU-2");
        closure.GetProperty("firstDay").GetString().Should().Be(SessionJourneys.Iso(Day));
        closure.GetProperty("reason").GetString().Should().Be("New ventilation.");
        closure.GetProperty("inForce").GetBoolean().Should().BeTrue();
        closure.GetProperty("affectedClasses").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("trainingSessionId").GetGuid().Should().Be(sessionId);
        var page = await administrator.GetFromJsonAsync<JsonElement>(Url);
        page.GetProperty("items").EnumerateArray().Should().ContainSingle().Which.GetProperty("id").GetGuid().Should().Be(id);

        var notice = await Mailbox.WaitForEmailAsync(Factory, account.Email, "A room you booked is closed");
        notice.Should().Contain("BRU-1").And.Contain($"/sessions/{sessionId}").And.NotContain("ventilation");

        var refused = await MoveToAsync(trainer, sessionId, "BRU-2", HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("RoomClosure.RoomClosed").And.NotContain("ventilation");

        (await administrator.PostAsync($"{Url}/{id}/lift", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var again = await administrator.PostAsync($"{Url}/{id}/lift", null);
        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await again.Content.ReadAsStringAsync()).Should().Contain("RoomClosure.AlreadyLifted");
        await MoveToAsync(trainer, sessionId, "BRU-2", HttpStatusCode.NoContent);
    }

    /// <summary>What cannot be a closure is refused, and a closure nobody recorded is not found.</summary>
    [Fact]
    public async Task AnInvalidOrMissingClosure_IsRefused()
    {
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        var refused = await administrator.PostAsJsonAsync(Url, new
        {
            rooms = new[] { "BRU-1" },
            firstDay = SessionJourneys.Iso(Day),
            lastDay = SessionJourneys.Iso(Day.AddDays(-1)),
            reason = "New ventilation."
        });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("RoomClosure.InvalidPeriod");
        (await administrator.PostAsJsonAsync(Url, new { rooms = new[] { "BRU-1" }, reason = "No days." }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await administrator.GetAsync($"{Url}/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await administrator.PostAsync($"{Url}/{Guid.NewGuid()}/lift", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await administrator.PostAsync($"{Url}/{Guid.Empty}/lift", null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>A trainer neither reads nor closes rooms, and a visitor is asked to sign in.</summary>
    [Fact]
    public async Task OnlyTheAdministration_ReadsAndClosesRooms()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        (await trainer.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await trainer.PostAsJsonAsync(Url, Closing(["BRU-1"]))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await trainer.PostAsync($"{Url}/{Guid.NewGuid()}/lift", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Factory.CreateClient().GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static object Closing(string[] rooms) => new
    {
        rooms,
        firstDay = SessionJourneys.Iso(Day),
        lastDay = SessionJourneys.Iso(Day),
        reason = "New ventilation."
    };

    // Holds the only class of the session in another managed room.
    private static async Task<HttpResponseMessage> MoveToAsync(HttpClient trainer, Guid sessionId, string roomCode, HttpStatusCode expected)
    {
        var occurrence = (await trainer.GetFromJsonAsync<JsonElement>($"/TrainingSession/{sessionId}")).GetProperty("occurrences")[0];
        var response = await trainer.PostAsJsonAsync("/TrainerReplacement/venue", new
        {
            trainingSessionId = sessionId,
            occurrenceId = occurrence.GetProperty("id").GetGuid(),
            expectedStart = occurrence.GetProperty("startsAt").GetDateTimeOffset(),
            place = new { roomCode, street = "Rue de la Loi 16", postalCode = "1000", city = "Brussels" },
            onsiteCapacity = 12,
            reason = "Another room."
        });
        response.StatusCode.Should().Be(expected);

        return response;
    }
}
