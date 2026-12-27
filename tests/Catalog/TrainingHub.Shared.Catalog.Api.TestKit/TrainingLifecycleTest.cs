using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainings;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// A training's life over HTTP: drafted or published, read, edited under a precondition, taken back
/// to a draft and offered again, deleted, and refused to anyone who does not own it.
/// </summary>
/// <remarks>
/// These facts used to be written twice, once per suite. They had already begun to drift
/// apart in the way two copies always do: neither copy was wrong, each simply asserted a little
/// more than the other. The CQRS copy checked the <c>ETag</c> on a read and the updated
/// representation on an edit; the layered copy checked that a refused delete leaves the row where
/// it was. Both halves are here, so both hosts now answer for the stronger claim.
/// <para>
/// That is the argument for the kit in one paragraph: a copy per suite is not two proofs of one
/// fact, it is two facts that happen to agree today.
/// </para>
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class TrainingLifecycleTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource, IServiceScopeSource
{
    // One definition of "a valid training", from the kit, rather than the copies of the same object
    // literal the two suites used to carry between them.
    private static CreateTrainingHttpRequest ValidCreation(string? title = null) =>
        TrainingRequests.Valid(title ?? $"Training {Guid.NewGuid():N}"[..25]);

    private static EditTrainingHttpRequest ValidEdition(string? title = null) => new()
    {
        Title = title ?? $"Updated {Guid.NewGuid():N}"[..25],
        Description = "Updated description for the training",
        Prerequisites = "Updated prerequisites",
        AcquiredSkills = "Updated acquired skills",
        Topics = ["Design"]
    };

    private static async Task<Guid> CreateTrainingAsync(HttpClient client, string? title = null)
    {
        var response = await client.PostAsJsonAsync("/Training", ValidCreation(title));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Guid>();
    }

    // -- Create --

    /// <summary>
    /// Create, valid data, returns 201.
    /// </summary>
    /// <remarks>
    /// ADR 0011 cites this endpoint as the precedent for answering a creation with the address of
    /// what was created. On the CQRS host the identifier is the one the command generated before it
    /// was dispatched, so the <c>Location</c> has to name that one and not another.
    /// </remarks>
    [Fact]
    public async Task Create_ValidData_Returns201()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await client.PostAsJsonAsync("/Training", ValidCreation());

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var trainingId = await response.Content.ReadFromJsonAsync<Guid>();
        response.Headers.Location.Should().NotBeNull();
        response.Headers.Location.AbsolutePath.Should().Be($"/Training/{trainingId}");
    }

    /// <summary>
    /// Create, invalid data, returns 400.
    /// </summary>
    [Fact]
    public async Task Create_InvalidData_Returns400()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await client.PostAsJsonAsync("/Training", new CreateTrainingHttpRequest
        {
            Title = "ab",
            Description = new string('a', 501),
            Prerequisites = new string('a', 501),
            AcquiredSkills = new string('a', 501),
            Topics = ["Programming"]
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Create, duplicate title for same trainer, returns 409.
    /// </summary>
    [Fact]
    public async Task Create_DuplicateTitleForSameTrainer_Returns409()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        const string title = "A Duplicated Title";
        await CreateTrainingAsync(client, title);

        var response = await client.PostAsJsonAsync("/Training", ValidCreation(title));

        // Title uniqueness per trainer is the one rule the aggregate cannot settle alone: it
        // crosses the whole stack, from IUniquenessTitleChecker down to the unique index.
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>
    /// Create, same title for another trainer, returns 201.
    /// </summary>
    [Fact]
    public async Task Create_SameTitleForAnotherTrainer_Returns201()
    {
        var title = $"Shared title {Guid.NewGuid():N}"[..30];

        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        (await client.PostAsJsonAsync("/Training", ValidCreation(title))).EnsureSuccessStatusCode();

        var otherClient = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        // The rule is scoped to a trainer, not global: the unique index is on (TrainerId, Title).
        // A rule tightened to the title alone would still refuse this, and would be wrong.
        var response = await otherClient.PostAsJsonAsync("/Training", ValidCreation(title));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    /// <summary>
    /// Create, no token, returns 401.
    /// </summary>
    [Fact]
    public async Task Create_NoToken_Returns401()
    {
        var client = Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/Training", ValidCreation());

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // -- Drafts (ADR 0226) --

    /// <summary>
    /// Create, a title alone as a draft, returns 201 and keeps what is missing missing.
    /// </summary>
    [Fact]
    public async Task Create_ADraftWithATitleAlone_Returns201AndIsADraft()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var trainingId = await CreateDraftAsync(client, "Docker basics");

        var draft = await ReadTrainingAsync(client, trainingId);
        draft.Status.Should().Be("Draft");
        draft.Title.Should().Be("Docker basics");
        draft.Description.Should().BeNull();
        draft.Prerequisites.Should().BeNull();
        draft.AcquiredSkills.Should().BeNull();
        draft.Topics.Should().BeEmpty();
    }

    /// <summary>
    /// Create, a title alone to publish, returns 400 naming the four missing parts, and creates
    /// nothing.
    /// </summary>
    /// <remarks>
    /// The status is written out or left out, because a creation that names none publishes.
    /// </remarks>
    /// <param name="status">The status the request names, or none.</param>
    [Theory]
    [InlineData("Published")]
    [InlineData(null)]
    public async Task Create_ATitleAloneToPublish_Returns400NamingEveryMissingPart(string? status)
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await client.PostAsJsonAsync(
            "/Training", new CreateTrainingHttpRequest { Title = "Docker basics", Status = status });

        await ShouldNameTheFourMissingPartsAsync(response);
        (await client.GetStringAsync("/Training/my-trainings")).Should().NotContain("Docker basics");
    }

    /// <summary>
    /// Create, a draft without a title, returns 400 and creates nothing.
    /// </summary>
    /// <param name="title">The absent title.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("     ")]
    public async Task Create_ADraftWithoutATitle_Returns400(string? title)
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await client.PostAsJsonAsync(
            "/Training", new CreateTrainingHttpRequest { Title = title!, Status = "Draft" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.GetFromJsonAsync<JsonElement>("/Training/my-trainings"))
            .GetProperty("totalCount").GetInt32().Should().Be(0);
    }

    /// <summary>
    /// Create, a draft whose description passes the limit, is refused, and one at the limit is saved:
    /// a draft may leave a part out, never break its rule.
    /// </summary>
    /// <param name="length">The length of the description.</param>
    /// <param name="expected">The status answered.</param>
    [Theory]
    [InlineData(500, HttpStatusCode.Created)]
    [InlineData(501, HttpStatusCode.BadRequest)]
    public async Task Create_ADraftWithADescriptionAroundItsLimit_KeepsTheLimit(int length, HttpStatusCode expected)
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await client.PostAsJsonAsync("/Training", new CreateTrainingHttpRequest
        {
            Title = "Docker basics",
            Description = new string('a', length),
            Status = "Draft"
        });

        response.StatusCode.Should().Be(expected);
    }

    /// <summary>
    /// Edit, a draft with no status named, keeps the new title and stays a draft.
    /// </summary>
    /// <param name="status">The status the request names, or none.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("Draft")]
    public async Task Edit_AnUnfinishedDraft_KeepsTheChangeAndStaysADraft(string? status)
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateDraftAsync(client, "Docker basics");

        var response = await EditAsync(
            client, trainingId, new EditTrainingHttpRequest { Title = "Docker in depth", Status = status });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var edited = await ReadTrainingAsync(client, trainingId);
        edited.Title.Should().Be("Docker in depth");
        edited.Description.Should().BeNull();
        edited.Status.Should().Be("Draft");
    }

    /// <summary>
    /// Edit, a draft completed and published in one request, returns 200 with the training on offer.
    /// </summary>
    [Fact]
    public async Task Edit_CompletingADraftAndPublishingIt_PutsItOnOffer()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateDraftAsync(client, "Docker basics");

        var response = await EditAsync(
            client, trainingId, TrainingRequests.ValidEdition("Docker in depth", status: "Published"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var answered = await response.Content.ReadFromJsonAsync<TrainingHttpResponse>();
        answered!.Status.Should().Be("Published");
        answered.Title.Should().Be("Docker in depth");
        answered.Description.Should().Be("An edited training description for integration testing");
        (await ReadTrainingAsync(client, trainingId)).Should().BeEquivalentTo(answered);
    }

    /// <summary>
    /// Publish, an unfinished draft, returns 400 with everything that is missing, by the route and by
    /// an edition alike, and the draft is left as it was.
    /// </summary>
    [Fact]
    public async Task Publish_AnUnfinishedDraft_Returns400NamingEveryMissingPart_AndStaysADraft()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateDraftAsync(client, "Docker basics");

        var byRoute = await client.PostAsync($"/Training/{trainingId}/publish", content: null);
        var byEdition = await EditAsync(
            client, trainingId, new EditTrainingHttpRequest { Title = "Docker in depth", Status = "Published" });

        await ShouldNameTheFourMissingPartsAsync(byRoute);
        await ShouldNameTheFourMissingPartsAsync(byEdition);
        var draft = await ReadTrainingAsync(client, trainingId);
        draft.Status.Should().Be("Draft");
        draft.Title.Should().Be("Docker basics", "a refused edition saves nothing");
    }

    /// <summary>
    /// Going back to a draft and correcting the training at the same moment, from the same version,
    /// admits one and refuses the other: neither writer erases what the other just did.
    /// </summary>
    [Fact]
    public async Task Edit_BackToADraftWhileAnotherCorrectionRuns_AdmitsOnlyOne()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);
        var entityTag = await client.GetETagAsync($"/Training/{trainingId}");

        var responses = await Task.WhenAll(
            client.PutWithIfMatchAsync(
                $"/Training/{trainingId}",
                TrainingRequests.ValidEdition("Back to a draft", prerequisites: null, status: "Draft"),
                entityTag),
            client.PutWithIfMatchAsync(
                $"/Training/{trainingId}", TrainingRequests.ValidEdition("Corrected on offer"), entityTag));

        responses.Select(response => response.StatusCode).Order().Should().Equal(
            HttpStatusCode.OK, HttpStatusCode.PreconditionFailed);
        var kept = await ReadTrainingAsync(client, trainingId);
        (kept.Title, kept.Status).Should().Be(
            responses[0].IsSuccessStatusCode ? ("Back to a draft", "Draft") : ("Corrected on offer", "Published"));
    }

    private static async Task<Guid> CreateDraftAsync(HttpClient client, string title)
    {
        var response = await client.PostAsJsonAsync("/Training", TrainingRequests.Draft(title));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return await response.Content.ReadFromJsonAsync<Guid>();
    }

    private static async Task<HttpResponseMessage> EditAsync(
        HttpClient client, Guid trainingId, EditTrainingHttpRequest edition) =>
        await client.PutWithIfMatchAsync(
            $"/Training/{trainingId}", edition, await client.GetETagAsync($"/Training/{trainingId}"));

    private static async Task ShouldNameTheFourMissingPartsAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = JsonElement.Parse(await response.Content.ReadAsStringAsync())
            .GetProperty("domainErrors")
            .EnumerateArray()
            .ToArray();
        errors.Select(error => error.GetProperty("errorCode").GetString())
            .Should().AllBe(TrainingErrorCodes.Incomplete.Value);
        errors.Select(error => error.GetProperty("errorMessage").GetString()).Should().BeEquivalentTo(
            "A published training needs a description.",
            "A published training needs prerequisites.",
            "A published training needs acquired skills.",
            "A published training needs at least one topic.");
    }

    // -- Reads --

    /// <summary>
    /// Get by id, existing, returns 200 with ETag.
    /// </summary>
    [Fact]
    public async Task GetById_Existing_Returns200WithETag()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);

        var response = await client.GetAsync($"/Training/{trainingId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.ETag.Should().NotBeNull("an edit needs the version this read served");
        var dto = await response.Content.ReadFromJsonAsync<TrainingHttpResponse>();
        dto!.Id.Should().Be(trainingId);
        dto.Topics.Should().Equal(
            ["Programming"],
            "the topics are read from their JSON column, which the CQRS host projects in SQL and "
            + "the layered host reads with the aggregate (ADR 0107)");
    }

    /// <summary>
    /// Get by id, non existent, returns 404.
    /// </summary>
    [Fact]
    public async Task GetById_NonExistent_Returns404()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await client.GetAsync($"/Training/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // -- Edit --

    /// <summary>
    /// Edit, as owner, returns 200 with the updated training and its new ETag.
    /// </summary>
    [Fact]
    public async Task Edit_AsOwner_Returns200WithTheUpdatedTrainingAndItsNewETag()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);

        var entityTag = await client.GetETagAsync($"/Training/{trainingId}");
        var response = await client.PutWithIfMatchAsync(
            $"/Training/{trainingId}", ValidEdition("Renamed Training"), entityTag);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        // The updated representation, with the new version in the ETag. The CQRS host used to
        // answer a bare 200 with neither — so a caller who edited twice in a row was guaranteed a
        // 412 on the second attempt, holding a version the first edit had just superseded, with no
        // way forward but another GET.
        var edited = await response.Content.ReadFromJsonAsync<TrainingHttpResponse>();
        edited!.Title.Should().Be("Renamed Training");

        response.Headers.ETag.Should().NotBeNull("the caller needs the new version to edit again");
        response.Headers.ETag!.ToString().Should().NotBe(
            entityTag, "the version it replaces is no longer current");
    }

    /// <summary>
    /// A suggested price is read back with its amount including VAT, and an edit that sends none
    /// withdraws it (ADR 0125).
    /// </summary>
    [Fact]
    public async Task IndicativePrice_IsReadBackWithItsVat_AndAnEditSendingNoneWithdrawsIt()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var created = await client.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("A Priced Training", indicativePrice: TrainingRequests.AnIndicativePrice()));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var trainingId = await created.Content.ReadFromJsonAsync<Guid>();

        var priced = await client.GetFromJsonAsync<TrainingHttpResponse>($"/Training/{trainingId}");
        priced!.IndicativePrice!.AmountExcludingVat.Should().Be(450m);
        priced.IndicativePrice.VatRate.Should().Be(21);
        priced.IndicativePrice.AmountIncludingVat.Should().Be(544.50m);

        var edited = await client.PutWithIfMatchAsync(
            $"/Training/{trainingId}", ValidEdition("A Priced Training"), await client.GetETagAsync($"/Training/{trainingId}"));
        edited.StatusCode.Should().Be(HttpStatusCode.OK);
        (await edited.Content.ReadFromJsonAsync<TrainingHttpResponse>())!.IndicativePrice.Should().BeNull(
            "an edit states the whole training, and this one suggests no price");
    }

    /// <summary>
    /// A suggested price at a rate Belgium does not apply is refused with its code, and one missing
    /// its rate is refused by the contract (ADR 0125).
    /// </summary>
    [Fact]
    public async Task IndicativePrice_AtAnUnknownRate_OrWithoutOne_IsRefused()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var unknownRate = await client.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("An Oddly Taxed Training", indicativePrice: TrainingRequests.AnIndicativePrice(19)));
        var noRate = await client.PostAsJsonAsync(
            "/Training",
            TrainingRequests.Valid("An Untaxed Training", indicativePrice: new IndicativePriceHttpRequest { AmountExcludingVat = 450m }));

        unknownRate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement.Parse(await unknownRate.Content.ReadAsStringAsync())
            .GetProperty("domainErrors")
            .EnumerateArray()
            .Select(error => error.GetProperty("errorCode").GetString())
            .Should().Contain(TrainingErrorCodes.UnknownVatRate.Value);
        noRate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// A title differing only by case is the same title for the database too: the column is
    /// declared case-insensitive, so the unique index refuses what the domain's check would have
    /// (ADR 0154).
    /// </summary>
    /// <remarks>
    /// Written beneath the domain, on purpose: through the API the uniqueness check answers first,
    /// and the test would prove the check rather than the index that holds the rule under a race.
    /// </remarks>
    [Fact]
    public async Task ATitleDifferingOnlyByCase_IsRefusedByTheIndexItself()
    {
        using var scope = Factory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<TrainingContext>();
        var trainerId = Guid.NewGuid();

        var collation = await context.Database
            .SqlQuery<string>(
                $"SELECT [collation_name] AS [Value] FROM [sys].[columns] WHERE [object_id] = OBJECT_ID(N'Training') AND [name] = N'Title'")
            .SingleAsync();
        await InsertTrainingAsync(context, trainerId, "Case Matters");
        var recased = () => InsertTrainingAsync(context, trainerId, "CASE MATTERS");

        collation.Should().Be(TrainingContext.TitleCollation);
        (await recased.Should().ThrowAsync<SqlException>())
            .Which.Number.Should().BeOneOf([2601, 2627], "a unique index refuses the second title");
    }

    private static Task<int> InsertTrainingAsync(TrainingContext context, Guid trainerId, string title) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO [Training]
                ([Id], [TrainerId], [Title], [Description], [Prerequisites], [AcquiredSkills], [Status], [Topics], [CreatedOn])
            VALUES
                ({Guid.NewGuid()}, {trainerId}, {title}, N'A description.', N'None.', N'Some.', N'Draft', N'[]', SYSUTCDATETIME())
            """);

    /// <summary>
    /// Edit, without if match, returns 428.
    /// </summary>
    [Fact]
    public async Task Edit_WithoutIfMatch_Returns428()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);

        var response = await client.PutAsJsonAsync($"/Training/{trainingId}", ValidEdition());

        // An unconditional write would let the caller overwrite changes they never saw.
        response.StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);
    }

    /// <summary>
    /// Edit, with stale if match, returns 412 and keeps the first edit.
    /// </summary>
    [Fact]
    public async Task Edit_WithStaleIfMatch_Returns412AndKeepsTheFirstEdit()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);

        // Both callers read the same version, as two users would from their form.
        var staleTag = await client.GetETagAsync($"/Training/{trainingId}");

        var first = await client.PutWithIfMatchAsync(
            $"/Training/{trainingId}", ValidEdition("First Edit Wins"), staleTag);
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        var second = await client.PutWithIfMatchAsync(
            $"/Training/{trainingId}", ValidEdition("Second Edit Lost"), staleTag);

        second.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);

        var reread = await client.GetFromJsonAsync<TrainingHttpResponse>($"/Training/{trainingId}");
        reread!.Title.Should().Be("First Edit Wins", "the second edit must not have overwritten the first");
    }

    /// <summary>
    /// Edit, as non owner, returns 404: somebody else's training is answered as one that does not
    /// exist, as a read of the same address answers it (ADR 0152).
    /// </summary>
    /// <remarks>
    /// With a valid <c>If-Match</c>, deliberately. Without one the request is refused for the
    /// missing precondition, and the 404 would prove only that authorization runs before that check
    /// — it would still pass with the ownership rule deleted.
    /// <para>
    /// The version is read by the owner, because the intruder can no longer obtain it: the read by
    /// identifier answers them 404. Handing them a version they could not have fetched is what
    /// keeps this about the write policy rather than about the read that precedes it.
    /// </para>
    /// </remarks>
    [Fact]
    public async Task Edit_AsNonOwner_Returns404()
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(owner);
        var entityTag = await owner.GetETagAsync($"/Training/{trainingId}");

        var intruder = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await intruder.PutWithIfMatchAsync(
            $"/Training/{trainingId}", ValidEdition(), entityTag);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        JsonElement.Parse(await response.Content.ReadAsStringAsync())
            .GetProperty("status").GetInt32().Should().Be(404, "a refusal leaves as Problem Details like every other failure");
    }

    // -- Delete --

    /// <summary>
    /// Delete, as owner, a withdrawn training, returns 204.
    /// </summary>
    [Fact]
    public async Task Delete_AsOwner_AWithdrawnTraining_Returns204()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);
        (await client.PostAsync($"/Training/{trainingId}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var response = await client.DeleteAsync($"/Training/{trainingId}");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // The status says accepted; this says gone. A delete that answers 204 and keeps the row is
        // the failure this endpoint is most likely to have.
        (await client.GetAsync($"/Training/{trainingId}")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Delete, as owner, a published training, returns 400 and deletes nothing: its owner withdraws
    /// it first, so nothing a visitor reads is one call from gone (ADR 0151).
    /// </summary>
    [Fact]
    public async Task Delete_AsOwner_APublishedTraining_Returns400()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);

        var response = await client.DeleteAsync($"/Training/{trainingId}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement.Parse(await response.Content.ReadAsStringAsync())
            .GetProperty("domainErrors")
            .EnumerateArray()
            .Select(error => error.GetProperty("errorCode").GetString())
            .Should().Contain(TrainingErrorCodes.StillPublished.Value);
        (await client.GetAsync($"/Training/{trainingId}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Delete, as non owner, returns 404 (ADR 0152).
    /// </summary>
    [Fact]
    public async Task Delete_AsNonOwner_Returns404()
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(owner);

        var intruder = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await intruder.DeleteAsync($"/Training/{trainingId}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Refused and still there: a 404 that had already deleted the row would be worse than a 204.
        (await owner.GetAsync($"/Training/{trainingId}")).StatusCode
            .Should().Be(HttpStatusCode.OK);
    }

    // -- Publish and unpublish (ADR 0050) --

    /// <summary>
    /// Create, a new training, is published.
    /// </summary>
    [Fact]
    public async Task Create_ANewTraining_IsPublished()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);

        var training = await ReadTrainingAsync(client, trainingId);

        training.Status.Should().Be("Published");
    }

    /// <summary>
    /// Unpublish, as owner, returns 204 and the training stays its owner's, as a draft.
    /// </summary>
    /// <remarks>
    /// The claim that separates withdrawing from deleting, over HTTP: the 204 is the same, and what
    /// follows is not. A training taken back answers 200 to its owner with its status changed, where
    /// a deleted one answers 404.
    /// </remarks>
    [Fact]
    public async Task Unpublish_AsOwner_Returns204AndTheTrainingSurvives()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);

        var response = await client.PostAsync($"/Training/{trainingId}/unpublish", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ReadTrainingAsync(client, trainingId)).Status.Should().Be("Draft");
    }

    /// <summary>
    /// Unpublish, then publish, puts the training back on offer.
    /// </summary>
    [Fact]
    public async Task Unpublish_ThenPublish_PutsTheTrainingBackOnOffer()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);

        (await client.PostAsync($"/Training/{trainingId}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.PostAsync($"/Training/{trainingId}/publish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await ReadTrainingAsync(client, trainingId)).Status.Should().Be("Published");
    }

    /// <summary>
    /// Unpublish, an already withdrawn training, returns 409.
    /// </summary>
    [Fact]
    public async Task Unpublish_AnAlreadyWithdrawnTraining_Returns409()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);
        (await client.PostAsync($"/Training/{trainingId}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var response = await client.PostAsync($"/Training/{trainingId}/unpublish", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>
    /// Publish, an already published training, returns 409.
    /// </summary>
    [Fact]
    public async Task Publish_AnAlreadyPublishedTraining_Returns409()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(client);

        var response = await client.PostAsync($"/Training/{trainingId}/publish", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>
    /// Unpublish, as non owner, returns 404 and changes nothing (ADR 0152).
    /// </summary>
    [Fact]
    public async Task Unpublish_AsNonOwner_Returns404()
    {
        var owner = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainingId = await CreateTrainingAsync(owner);

        var intruder = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await intruder.PostAsync($"/Training/{trainingId}/unpublish", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadTrainingAsync(owner, trainingId)).Status.Should().Be("Published");
    }

    /// <summary>
    /// Unpublish, a training that does not exist, returns 404.
    /// </summary>
    [Fact]
    public async Task Unpublish_ANonExistentTraining_Returns404()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var response = await client.PostAsync($"/Training/{Guid.NewGuid()}/unpublish", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Unpublish, a training at the catalog limit, frees a place for another.
    /// </summary>
    /// <remarks>
    /// The invariant with the widest blast radius in ADR 0050, end to end: the quota counts what is
    /// on offer, so a full catalog is one a trainer can still work in. Before this, ten trainings
    /// ended a trainer's catalog for ever unless they destroyed one.
    /// </remarks>
    [Fact]
    public async Task Unpublish_AtTheCatalogLimit_FreesAPlace()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var first = await CreateTrainingAsync(client);
        for (var i = 1; i < Training.MaximumPerTrainer; i++)
        {
            await CreateTrainingAsync(client);
        }

        // Full: the eleventh is refused.
        (await client.PostAsJsonAsync("/Training", ValidCreation())).StatusCode
            .Should().Be(HttpStatusCode.BadRequest);

        (await client.PostAsync($"/Training/{first}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // A place freed without a row destroyed.
        (await client.PostAsJsonAsync("/Training", ValidCreation())).StatusCode
            .Should().Be(HttpStatusCode.Created);

        // And the draft cannot come back while the catalog is full again — the hole a
        // quota on published trainings would otherwise leave open.
        (await client.PostAsync($"/Training/{first}/publish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Unpublish, a training, keeps its title taken.
    /// </summary>
    [Fact]
    public async Task Unpublish_ATraining_KeepsItsTitleTaken()
    {
        var client = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var title = $"Withdrawn {Guid.NewGuid():N}"[..25];
        var trainingId = await CreateTrainingAsync(client, title);

        (await client.PostAsync($"/Training/{trainingId}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Taken, but by something its owner can see, republish or rename — so the refusal names
        // something actionable rather than something invisible (ADR 0050).
        (await client.PostAsJsonAsync("/Training", ValidCreation(title))).StatusCode
            .Should().Be(HttpStatusCode.Conflict);
    }

    private static async Task<TrainingHttpResponse> ReadTrainingAsync(HttpClient client, Guid trainingId)
    {
        var response = await client.GetAsync($"/Training/{trainingId}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TrainingHttpResponse>())!;
    }
}
