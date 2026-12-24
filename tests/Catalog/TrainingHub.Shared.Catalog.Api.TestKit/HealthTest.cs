using System.Diagnostics;
using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// Proves both health endpoints against the real dependencies, on both hosts.
/// </summary>
/// <remarks>
/// The suites run actual SQL Server and SeaweedFS containers and an SMTP server, so a green
/// <c>/health/ready</c> here is an end-to-end fact about all five probes — the database, the
/// signed object-store read, the SMTP connect-and-quit, the poison gauge and the pending
/// migrations — not a mock's opinion of them. The last of those is green for a reason worth
/// stating: the host boots as Development, so it has just applied both contexts' migrations and
/// the probe finds nothing pending (ADR 0045). The body assertion is ADR 0037's no-secrets claim
/// made executable: each entry carries a name and a status, and any new field — a description, an
/// exception, a duration — fails the test before it reaches an anonymous endpoint.
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class HealthTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource, IServerErrorSource
{
    // Three of the collector's ten-second polls: the first may land while the host is starting.
    private static readonly TimeSpan CollectorPatience = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Live endpoint, answers healthy, to an anonymous caller.
    /// </summary>
    [Fact]
    public async Task LiveEndpoint_AnswersHealthy_ToAnAnonymousCaller()
    {
        var client = Factory.CreateClient();

        var response = await client.GetAsync("/health/live");

        response.StatusCode.Should().Be(HttpStatusCode.OK,
            "liveness runs no checks: a 200 means the process is up and routing, and an " +
            "orchestrator holding no token must be able to ask");
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    /// <summary>
    /// Ready endpoint, names every dependency, and nothing else.
    /// </summary>
    [Fact]
    public async Task ReadyEndpoint_NamesEveryDependency_AndNothingElse()
    {
        var client = Factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        response.StatusCode.Should().Be(HttpStatusCode.OK,
            "the suite runs the real database, object store and mail relay, so readiness " +
            "should find every dependency reachable");

        using var report = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        report.RootElement.GetProperty("status").GetString().Should().Be("Healthy");

        var checks = report.RootElement.GetProperty("checks").EnumerateArray().ToArray();

        checks.Select(check => check.GetProperty("name").GetString())
            .Should().BeEquivalentTo(["sql", "s3", "smtp", "outbox", "migrations"],
                "readiness answers for exactly the world ADR 0037 names — database, object " +
                "store, mail relay, outbox — plus the schema ADR 0045 added to it, no more and " +
                "no fewer");

        foreach (var check in checks)
        {
            check.GetProperty("status").GetString().Should().Be("Healthy");

            // The no-secrets claim, executable: a name, a status, and not one field more — no
            // description, no exception message, no duration on an anonymous endpoint.
            check.EnumerateObject().Select(property => property.Name)
                .Should().BeEquivalentTo(["name", "status"]);
        }
    }

    /// <summary>
    /// Dashboard, serves its page, in development.
    /// </summary>
    /// <remarks>
    /// Runs because <c>ApiFactory</c> hosts in Development — the only environment the dashboard
    /// exists in, by the same bargain as Scalar's reference UI (ADR 0037).
    /// </remarks>
    [Fact]
    public async Task Dashboard_ServesItsPage_InDevelopment()
    {
        var client = Factory.CreateClient();

        var response = await client.GetAsync("/healthchecks-ui");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("text/html");
    }

    /// <summary>
    /// Ui endpoint, speaks the dashboard format, in development.
    /// </summary>
    /// <remarks>
    /// The dashboard's own endpoint answers the same five probes as <c>/health/ready</c> but in
    /// the UI's format — an <c>entries</c> object keyed by check name, descriptions and durations
    /// included. That richer body is exactly what ADR 0037 keeps off the production surface,
    /// which is why this endpoint only exists where the page that reads it does.
    /// </remarks>
    [Fact]
    public async Task UiEndpoint_SpeaksTheDashboardFormat_InDevelopment()
    {
        var client = Factory.CreateClient();

        var response = await client.GetAsync("/health/ui");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var report = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        report.RootElement.GetProperty("status").GetString().Should().Be("Healthy");
        report.RootElement.GetProperty("entries").EnumerateObject().Select(entry => entry.Name)
            .Should().BeEquivalentTo(["sql", "s3", "smtp", "outbox", "migrations"],
                "the dashboard reads the same five probes readiness answers for");
    }

    /// <summary>
    /// Dashboard, shows the probes of its host, in development.
    /// </summary>
    /// <remarks>
    /// The page and <c>/health/ui</c> can both answer while the dashboard stays empty: what the
    /// page draws is what the collector stored after polling the host, served at
    /// <c>/healthchecks-api</c>. Only the names are held here. The stored statuses are up to one
    /// poll old, so another test's poisoned message may still degrade the outbox's.
    /// </remarks>
    [Fact]
    public async Task Dashboard_ShowsTheProbesOfItsHost_InDevelopment()
    {
        var client = Factory.CreateClient();
        var waited = Stopwatch.StartNew();
        string body;
        string?[] probes;

        do
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100));

            body = await client.GetStringAsync("/healthchecks-api");

            using var dashboard = JsonDocument.Parse(body);

            probes =
            [
                .. dashboard.RootElement.EnumerateArray()
                    .SelectMany(host => host.GetProperty("entries").EnumerateArray())
                    .Select(entry => entry.GetProperty("name").GetString()),
            ];
        }
        while (!probes.Contains("sql") && waited.Elapsed < CollectorPatience);

        probes.Should().BeEquivalentTo(["sql", "s3", "smtp", "outbox", "migrations"],
            "the collector polls its own host and the page draws what it stored, but after {0} the " +
            "dashboard answered {1} and the host had logged: {2}",
            waited.Elapsed, body, string.Join(Environment.NewLine, Factory.ServerErrors));
    }
}
