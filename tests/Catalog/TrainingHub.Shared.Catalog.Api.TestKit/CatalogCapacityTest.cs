using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainings;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainers;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// The catalog-capacity rule over HTTP, on both hosts: the tenth training is created, the
/// eleventh is refused with the domain's own code.
/// </summary>
/// <remarks>
/// The rule itself — no trainer publishes more than <see cref="Training.MaximumPerTrainer"/>
/// trainings — is the aggregate's, proven in the domain suite against a mocked counter. What only
/// this suite can prove is the whole chain: the repository counting real rows, the factory
/// refusing on the real count, and the refusal leaving as a problem document a caller can branch
/// on. Walking to the limit one POST at a time is the price of that proof, paid once here rather
/// than once per host.
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class CatalogCapacityTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource, IServiceScopeSource
{
    /// <summary>Two different titles competing for the last place get one creation and one domain refusal.</summary>
    [Fact]
    public async Task TwoCreations_WithOnePlaceLeft_AdmitOnlyOneTitle()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        for (var index = 1; index < Training.MaximumPerTrainer; index++)
        {
            using var created = await client.PostAsJsonAsync("/Training", TrainingRequests.Valid($"Existing title {index}"));
            created.EnsureSuccessStatusCode();
        }

        var responses = await Task.WhenAll(
            client.PostAsJsonAsync("/Training", TrainingRequests.Valid("Last place alpha")),
            client.PostAsJsonAsync("/Training", TrainingRequests.Valid("Last place beta")));

        responses.Select(response => response.StatusCode).Order().Should().Equal(
            HttpStatusCode.Created, HttpStatusCode.BadRequest);
        var refusal = responses.Single(response => response.StatusCode == HttpStatusCode.BadRequest);
        var problem = await refusal.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("domainErrors").EnumerateArray()
            .Select(error => error.GetProperty("errorCode").GetString())
            .Should().Contain(TrainingErrorCodes.CatalogFull.Value);

        using var scope = Factory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<TrainingContext>();
        var trainer = await client.GetFromJsonAsync<TrainerHttpResponse>("/Trainer/me");
        var trainerId = TrainerId.Create(trainer!.Id);
        (await context.Trainings.CountAsync(training => training.TrainerId == trainerId))
            .Should().Be(Training.MaximumPerTrainer);
    }

    /// <summary>
    /// Hold the first lock while a second connection attempts to take it without waiting.
    /// This proves exclusion even if the two HTTP requests happen to execute sequentially.
    /// </summary>
    [Fact]
    public async Task LockQuota_WithAnotherWriter_OnlyBlocksTheSameTrainer()
    {
        var first = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var second = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var owner = TrainerId.Create((await first.GetFromJsonAsync<TrainerHttpResponse>("/Trainer/me"))!.Id);
        var other = TrainerId.Create((await second.GetFromJsonAsync<TrainerHttpResponse>("/Trainer/me"))!.Id);

        using var writer = Factory.CreateScope();
        using var contender = Factory.CreateScope();
        var repository = contender.ServiceProvider.GetRequiredService<ITrainingRepository>();
        var database = contender.ServiceProvider.GetRequiredService<TrainingContext>().Database;
        await database.OpenConnectionAsync();
        await database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 0");
        try
        {
            await using (var held = await writer.ServiceProvider.GetRequiredService<ITrainingRepository>().LockQuotaAsync(owner))
            {
                await using (var unrelated = await repository.LockQuotaAsync(other))
                {
                    await unrelated.CommitAsync(CancellationToken.None);
                }

                Func<Task> compete = async () =>
                {
                    await using var unexpected = await repository.LockQuotaAsync(owner);
                };
                var timeout = await compete.Should().ThrowAsync<SqlException>();
                timeout.Which.Number.Should().Be(1222);
            }

            await using var released = await repository.LockQuotaAsync(owner);
            await released.CommitAsync(CancellationToken.None);
        }
        finally
        {
            await database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT -1");
            await database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// A full catalog, refuses the next training and no sooner.
    /// </summary>
    [Fact]
    public async Task AFullCatalog_RefusesTheNextTrainingAndNoSooner()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        // Walk to the boundary: every training up to and including the last allowed one is
        // accepted. Asserting each answer is the "and no sooner" half of the claim — a guard
        // that tripped at nine would pass a test that only poked the eleventh.
        for (var published = 1; published <= Training.MaximumPerTrainer; published++)
        {
            var accepted = await client.PostAsJsonAsync(
                "/Training", TrainingRequests.Valid($"Catalog training {published:D2}"));

            accepted.StatusCode.Should().Be(
                HttpStatusCode.Created,
                $"training {published} of {Training.MaximumPerTrainer} is still within the catalog's capacity");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/Training")
        {
            Content = JsonContent.Create(TrainingRequests.Valid("One training too many"))
        };
        request.Headers.AcceptLanguage.ParseAdd("fr");
        var refused = await client.SendAsync(request);

        // The refusal is a business failure like any other (ADR 0016): a problem document whose
        // domain code names the rule, so a caller can tell "your catalog is full" apart from
        // "that title is taken" without parsing prose.
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        refused.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        var body = JsonElement.Parse(await refused.Content.ReadAsStringAsync());
        var refusal = body.GetProperty("domainErrors").EnumerateArray().Single();
        refusal.GetProperty("errorCode").GetString().Should().Be(TrainingErrorCodes.CatalogFull.Value);

        // The limit crosses the translation: the sentence is French and still says how many (ADR 0218).
        refusal.GetProperty("errorMessage").GetString()
            .Should().Be($"Un formateur ne peut pas publier plus de {Training.MaximumPerTrainer} formations.");
    }

    /// <summary>
    /// A full catalog, still takes a draft, and refuses to publish it by either way: the draft is
    /// saved and stays a draft (ADR 0226).
    /// </summary>
    [Fact]
    public async Task AFullCatalog_StillTakesADraft_AndRefusesToPublishIt()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        await FillCatalogAsync(client, Training.MaximumPerTrainer);

        var draft = await CreateACompleteDraftAsync(client, "An eleventh training in the making");

        await ShouldFindTheCatalogFullAsync(await client.PostAsync($"/Training/{draft}/publish", content: null));
        await ShouldFindTheCatalogFullAsync(await PublishByEditionAsync(client, draft, "An eleventh training, renamed"));

        var kept = await client.GetFromJsonAsync<TrainingHttpResponse>($"/Training/{draft}");
        kept!.Status.Should().Be("Draft");
        kept.Title.Should().Be("An eleventh training in the making", "a refused publication saves nothing");
    }

    /// <summary>
    /// Fifteen drafts beside nine published trainings, leave the tenth place free.
    /// </summary>
    [Fact]
    public async Task ManyDrafts_TakeNoPlaceInTheQuota()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        await FillCatalogAsync(client, Training.MaximumPerTrainer - 1);
        var last = Guid.Empty;
        for (var index = 1; index <= 15; index++)
        {
            last = await CreateACompleteDraftAsync(client, $"Draft number {index:D2}");
        }

        (await client.PostAsync($"/Training/{last}/publish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await client.GetFromJsonAsync<TrainingHttpResponse>($"/Training/{last}"))!
            .Status.Should().Be("Published");
    }

    /// <summary>
    /// Two drafts published at the same moment with one place left, whichever way each one goes,
    /// put one on offer and leave the other a draft.
    /// </summary>
    /// <param name="firstByEdition">Whether the first draft is published by an edition.</param>
    /// <param name="secondByEdition">Whether the second draft is published by an edition.</param>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task TwoDraftsPublishedAtOnce_WithOnePlaceLeft_PutOnlyOneOnOffer(
        bool firstByEdition, bool secondByEdition)
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        await FillCatalogAsync(client, Training.MaximumPerTrainer - 1);
        var first = await CreateACompleteDraftAsync(client, "The first of two drafts");
        var second = await CreateACompleteDraftAsync(client, "The second of two drafts");

        var responses = await Task.WhenAll(
            PublishAsync(first, "The first of two drafts", firstByEdition),
            PublishAsync(second, "The second of two drafts", secondByEdition));

        await ShouldFindTheCatalogFullAsync(
            responses.Should().ContainSingle(response => !response.IsSuccessStatusCode).Which);
        var statuses = new List<string>();
        foreach (var trainingId in new[] { first, second })
        {
            statuses.Add((await client.GetFromJsonAsync<TrainingHttpResponse>($"/Training/{trainingId}"))!.Status);
        }

        statuses.Should().BeEquivalentTo("Published", "Draft");

        Task<HttpResponseMessage> PublishAsync(Guid trainingId, string title, bool byEdition) => byEdition
            ? PublishByEditionAsync(client, trainingId, title)
            : client.PostAsync($"/Training/{trainingId}/publish", content: null);
    }

    /// <summary>
    /// While another writer holds the trainer's quota, publishing a draft by an edition waits for its
    /// turn, and saving a draft does not, since it takes no place.
    /// </summary>
    /// <remarks>
    /// The exclusion the race above relies on, proven even if its two requests happen to run one after
    /// the other. SQL Server itself says who waits for the writer, so no delay decides the outcome.
    /// </remarks>
    [Fact]
    public async Task AQuotaHeldByAnotherWriter_DelaysAPublicationByEdition_AndNoDraft()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var owner = TrainerId.Create((await client.GetFromJsonAsync<TrainerHttpResponse>("/Trainer/me"))!.Id);
        var draft = await CreateACompleteDraftAsync(client, "A draft waiting for its turn");
        var entityTag = await client.GetETagAsync($"/Training/{draft}");

        using var writer = Factory.CreateScope();
        Task<HttpResponseMessage> publication;
        await using (await writer.ServiceProvider.GetRequiredService<ITrainingRepository>().LockQuotaAsync(owner))
        {
            await CreateACompleteDraftAsync(client, "A draft nobody has to wait for");

            publication = client.PutWithIfMatchAsync(
                $"/Training/{draft}",
                TrainingRequests.ValidEdition("A draft waiting for its turn", status: "Published"),
                entityTag);

            (await WaitsForAsync(writer.ServiceProvider.GetRequiredService<TrainingContext>(), publication))
                .Should().BeTrue("the place it takes is counted under the trainer's lock");
        }

        (await publication).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Whether the request ends up waiting for the lock the writer's session holds, rather than
    /// completing beside it.
    /// </summary>
    private async Task<bool> WaitsForAsync(TrainingContext writer, Task request)
    {
        var holder = await writer.Database.SqlQuery<short>($"SELECT @@SPID AS [Value]").SingleAsync();
        using var scope = Factory.CreateScope();
        var observer = scope.ServiceProvider.GetRequiredService<TrainingContext>().Database;

        while (!request.IsCompleted)
        {
            var waiting = await observer
                .SqlQuery<int>(
                    $"SELECT COUNT(*) AS [Value] FROM [sys].[dm_exec_requests] WHERE [blocking_session_id] = {holder}")
                .SingleAsync();
            if (waiting > 0)
            {
                return true;
            }

            await Task.Delay(20);
        }

        return false;
    }

    private static async Task FillCatalogAsync(HttpClient client, int count)
    {
        for (var index = 1; index <= count; index++)
        {
            using var created = await client.PostAsJsonAsync(
                "/Training", TrainingRequests.Valid($"Catalog training {index:D2}"));
            created.StatusCode.Should().Be(HttpStatusCode.Created);
        }
    }

    private static async Task<Guid> CreateACompleteDraftAsync(HttpClient client, string title)
    {
        var complete = TrainingRequests.Valid(title);
        using var created = await client.PostAsJsonAsync("/Training", new CreateTrainingHttpRequest
        {
            Title = complete.Title,
            Description = complete.Description,
            Prerequisites = complete.Prerequisites,
            AcquiredSkills = complete.AcquiredSkills,
            Topics = complete.Topics,
            Status = "Draft"
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);

        return await created.Content.ReadFromJsonAsync<Guid>();
    }

    private static async Task<HttpResponseMessage> PublishByEditionAsync(HttpClient client, Guid trainingId, string title)
        => await client.PutWithIfMatchAsync(
            $"/Training/{trainingId}",
            TrainingRequests.ValidEdition(title, status: "Published"),
            await client.GetETagAsync($"/Training/{trainingId}"));

    private static async Task ShouldFindTheCatalogFullAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement.Parse(await response.Content.ReadAsStringAsync())
            .GetProperty("domainErrors")
            .EnumerateArray()
            .Select(error => error.GetProperty("errorCode").GetString())
            .Should().Equal(TrainingErrorCodes.CatalogFull.Value);
    }

    /// <summary>
    /// A withheld training, still holds its place in the quota.
    /// </summary>
    /// <remarks>
    /// The half of ADR 0052 that had to land in the same commit as the state itself, proven where
    /// only this suite can prove it: the specification, the repository's real count and the
    /// factory's refusal, over the wire. Going back to a draft frees a slot and being moderated does not —
    /// otherwise being moderated would hand a trainer at the limit room for a replacement, which is
    /// a perverse incentive rather than a lifecycle.
    /// <para>
    /// The withholding goes through the administrative endpoint, by an administrator's own token.
    /// It went through a scope while no endpoint reached it, which proved the quota and nothing
    /// about the caller; now that the use cases exist, the whole chain is one run — two callers,
    /// two tokens, and a rule neither of them can see.
    /// </para>
    /// </remarks>
    [Fact]
    public async Task AWithheldTraining_StillHoldsItsPlaceInTheQuota()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var first = Guid.Empty;

        for (var published = 1; published <= Training.MaximumPerTrainer; published++)
        {
            var created = await client.PostAsJsonAsync(
                "/Training", TrainingRequests.Valid($"Catalog training {published:D2}"));

            created.EnsureSuccessStatusCode();

            if (published == 1)
            {
                first = await created.Content.ReadFromJsonAsync<Guid>();
            }
        }

        await WithholdAsync(first);

        var refused = await client.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("The replacement moderation must not permit"));

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest,
            "a slot freed by being moderated would reward the moderation");

        var body = JsonElement.Parse(await refused.Content.ReadAsStringAsync());
        body.GetProperty("domainErrors")
            .EnumerateArray()
            .Select(error => error.GetProperty("errorCode").GetString())
            .Should().Contain(TrainingErrorCodes.CatalogFull.Value);
    }

    /// <remarks>
    /// A separate request by a separate caller, which is what makes the count the next POST triggers
    /// read a committed row rather than a change tracker shared with it.
    /// </remarks>
    private async Task WithholdAsync(Guid trainingId)
    {
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        var withheld = await administrator.PostAsJsonAsync(
            $"/Administration/trainings/{trainingId}/withhold",
            new WithholdTrainingHttpRequest { Reason = "Withheld for the purposes of this proof." });

        withheld.EnsureSuccessStatusCode();
    }
}
