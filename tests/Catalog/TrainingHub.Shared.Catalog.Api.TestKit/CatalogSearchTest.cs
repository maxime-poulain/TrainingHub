using System.Data.Common;
using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainers;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Infrastructure.Search;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Search;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// The public catalog over HTTP, on both hosts: what a visitor with no token can find, and what
/// the write side has to do before they can (ADR 0059).
/// </summary>
/// <remarks>
/// The only suite here that proves the whole chain of the Search Indexing context end to end: a
/// write commits its fact, the delivery worker replays it into the index after the commit
/// (ADR 0002, ADR 0025), and an anonymous read answers from the index rather than from the
/// trainings table. Everything in between is exercised elsewhere against substitutes; none of it
/// proves that a visitor eventually sees anything.
/// <para>
/// Every assertion polls, because the index is eventually consistent by design and that is the
/// property under test rather than a nuisance to work around. The polling shape is
/// <c>OutboxTest.WaitForMessageAsync</c>'s.
/// </para>
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class CatalogSearchTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IServiceScopeSource, IHttpClientSource
{
    /// <summary>
    /// A published training, becomes findable by a word of its title, to a caller with no token.
    /// </summary>
    /// <remarks>
    /// Anonymous on purpose: every other read of this API is refused <c>401</c> without one, and the
    /// difference is the whole point of the fourth controller base. The term is one word of the
    /// title rather than the title itself, because matching a whole string would pass against an
    /// index that had never been tokenized.
    /// </remarks>
    [Fact]
    public async Task APublishedTraining_BecomesFindableByAWordOfItsTitle_ToACallerWithNoToken()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var created = await trainer.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("Hexagonal Architecture Explained"));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var trainingId = await created.Content.ReadFromJsonAsync<Guid>();

        (await WaitForCatalogAsync("hexagonal", holds: trainingId)).Should().Contain(trainingId);
    }

    /// <summary>
    /// A draft, is in no answer a visitor gets until it is published, and the newest trainings are
    /// ordered by that first publication, which taking one back and offering it again does not change.
    /// </summary>
    /// <remarks>
    /// The training created after the draft is waited for first, so the draft's own fact was delivered
    /// before the absence is asserted (ADR 0226).
    /// </remarks>
    [Fact]
    public async Task ADraft_IsFoundByNobody_AndTakesItsPlaceFromItsFirstPublication()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var created = await trainer.PostAsJsonAsync("/Training", TrainingRequests.Draft("Drafting Early"));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var draft = await created.Content.ReadFromJsonAsync<Guid>();
        var other = await CreatedAsync(trainer, "Drafting Never");

        (await WaitForCatalogAsync("drafting", holds: other)).Should().Equal(other);
        var anonymous = Factory.CreateClient();
        (await anonymous.GetAsync($"/Catalog/trainings/{draft}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await trainer.PutWithIfMatchAsync(
                $"/Training/{draft}",
                TrainingRequests.ValidEdition("Drafting Early", status: "Published"),
                await trainer.GetETagAsync($"/Training/{draft}")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await WaitForCatalogAsync("drafting", holds: draft)).Should().Equal(draft, other);

        (await trainer.PostAsync($"/Training/{other}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WaitForCatalogAsync("drafting", holdsNot: other)).Should().Equal(draft);
        (await trainer.PostAsync($"/Training/{other}/publish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WaitForCatalogAsync("drafting", holds: other)).Should().Equal(
            [draft, other], "offering a training again does not make it new");
    }

    /// <summary>
    /// A training taken back to a draft, leaves the catalog.
    /// </summary>
    /// <remarks>
    /// The defect ADR 0050 named from the other end: without the removal, an index would go on
    /// serving a training its owner has taken back, and the state would be a lie the write side
    /// alone could not detect.
    /// </remarks>
    [Fact]
    public async Task AWithdrawnTraining_LeavesTheCatalog()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var created = await trainer.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("Withdrawn Before Long"));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var trainingId = await created.Content.ReadFromJsonAsync<Guid>();

        (await WaitForCatalogAsync("withdrawn", holds: trainingId)).Should().Contain(trainingId);

        (await trainer.PostAsync($"/Training/{trainingId}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await WaitForCatalogAsync("withdrawn", holdsNot: trainingId)).Should().NotContain(trainingId);
    }

    /// <summary>
    /// A suspended trainer's catalog, leaves public view, and comes back when the sanction is
    /// lifted.
    /// </summary>
    /// <remarks>
    /// The end of the chain ADR 0056 designed, asserted where it matters: not on a column, but on
    /// what somebody outside the product can see. The lifting is half the fact — an index that had
    /// deleted the entries would need the catalog read back to rebuild them, which is precisely
    /// the design that record rejected.
    /// </remarks>
    [Fact]
    public async Task ASuspendedTrainersCatalog_LeavesPublicView_AndComesBackWhenTheSanctionIsLifted()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainerId = (await trainer.GetFromJsonAsync<TrainerHttpResponse>("/Trainer/me"))!.Id;

        var created = await trainer.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("Sanctioned Catalog Entry"));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var trainingId = await created.Content.ReadFromJsonAsync<Guid>();

        (await WaitForCatalogAsync("sanctioned", holds: trainingId)).Should().Contain(trainingId);

        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        (await administrator.PostAsJsonAsync(
                $"/Administration/trainers/{trainerId}/suspend",
                new SuspendTrainerHttpRequest { Reason = "Repeated breaches of the content policy." }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await WaitForCatalogAsync("sanctioned", holdsNot: trainingId)).Should().NotContain(trainingId);

        (await administrator.PostAsync(
                $"/Administration/trainers/{trainerId}/reinstate", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await WaitForCatalogAsync("sanctioned", holds: trainingId)).Should().Contain(trainingId);
    }

    /// <summary>
    /// A term longer than a title, is refused rather than answered with an empty page.
    /// </summary>
    /// <remarks>
    /// An empty page is a legitimate answer to a good question, so it must not also be the answer to
    /// a bad one — the reading ADR 0055 gives an unknown status, applied to a term.
    /// </remarks>
    [Fact]
    public async Task ATermLongerThanATitle_IsRefusedRatherThanAnsweredWithAnEmptyPage()
    {
        var anonymous = Factory.CreateClient();

        var refused = await anonymous.GetAsync(
            $"/Catalog/trainings?term={new string('a', 101)}");

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// The catalogs facets, follow what is offered, to a caller with no token.
    /// </summary>
    /// <remarks>
    /// The whole chain of ADR 0069 in one fact: publishing files the training under its topic
    /// through the outbox, and withdrawing takes the shelf away — absent rather than zero, because
    /// a facet is a way into the catalog and an empty shelf leads nowhere.
    /// </remarks>
    [Fact]
    public async Task TheCatalogsFacets_FollowWhatIsOffered_ToACallerWithNoToken()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var created = await trainer.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("Leading Without Fear", topics: ["Leadership"]));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var trainingId = await created.Content.ReadFromJsonAsync<Guid>();

        var facets = await WaitForFacetsAsync(holds: "Leadership");
        facets.Should().ContainKey("Leadership").WhoseValue.Should().BeGreaterThanOrEqualTo(1);

        (await trainer.PostAsync($"/Training/{trainingId}/unpublish", content: null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await WaitForFacetsAsync(holdsNot: "Leadership")).Should().NotContainKey("Leadership",
            "a facet nothing offered declares is absent rather than zero (ADR 0069)");
    }

    /// <summary>
    /// Searching a shelf, answers only trainings filed under it.
    /// </summary>
    /// <remarks>
    /// Both trainings are waited into the unfiltered catalog first, so the absence the filtered
    /// read asserts is a refusal rather than an index that has not caught up yet.
    /// </remarks>
    [Fact]
    public async Task SearchingAShelf_AnswersOnlyTrainingsFiledUnderIt()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var design = await trainer.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("Sketching Interfaces", topics: ["Design"]));
        design.StatusCode.Should().Be(HttpStatusCode.Created);
        var designId = await design.Content.ReadFromJsonAsync<Guid>();

        var marketing = await trainer.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("Selling Interfaces", topics: ["Marketing"]));
        marketing.StatusCode.Should().Be(HttpStatusCode.Created);
        var marketingId = await marketing.Content.ReadFromJsonAsync<Guid>();

        (await WaitForCatalogAsync("interfaces", holds: designId)).Should().Contain(designId);
        (await WaitForCatalogAsync("interfaces", holds: marketingId)).Should().Contain(marketingId);

        var anonymous = Factory.CreateClient();
        var page = await anonymous.GetAsync(
            "/Catalog/trainings?term=interfaces&topic=Design&page=1&pageSize=50");
        page.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await page.Content.ReadFromJsonAsync<JsonElement>();
        var shelf = body.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .ToList();

        shelf.Should().Contain(designId).And.NotContain(marketingId);
    }

    /// <summary>
    /// Two shelves, answer their union, to a caller with no token.
    /// </summary>
    /// <remarks>
    /// ADR 0080 over the wire, on the one point that could be got backwards: a training answers as
    /// soon as it sits on <em>at least one</em> of the ticked shelves. The third training is what
    /// makes the fact say something — a union that swallowed it would be no filter at all — and all
    /// three are waited into the unfiltered catalog first, so what the filtered read leaves out is a
    /// refusal rather than an index that has not caught up.
    /// <para>
    /// The parameter repeats rather than joining, which is the half that keeps every address shared
    /// before this change answering what it answered then.
    /// </para>
    /// </remarks>
    [Fact]
    public async Task TwoShelves_AnswerTheirUnion_ToACallerWithNoToken()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var design = await trainer.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("Shelving Sketches", topics: ["Design"]));
        design.StatusCode.Should().Be(HttpStatusCode.Created);
        var designId = await design.Content.ReadFromJsonAsync<Guid>();

        var marketing = await trainer.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("Shelving Pitches", topics: ["Marketing"]));
        marketing.StatusCode.Should().Be(HttpStatusCode.Created);
        var marketingId = await marketing.Content.ReadFromJsonAsync<Guid>();

        var leadership = await trainer.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("Shelving Teams", topics: ["Leadership"]));
        leadership.StatusCode.Should().Be(HttpStatusCode.Created);
        var leadershipId = await leadership.Content.ReadFromJsonAsync<Guid>();

        (await WaitForCatalogAsync("shelving", holds: designId)).Should().Contain(designId);
        (await WaitForCatalogAsync("shelving", holds: marketingId)).Should().Contain(marketingId);
        (await WaitForCatalogAsync("shelving", holds: leadershipId)).Should().Contain(leadershipId);

        var anonymous = Factory.CreateClient();
        var shelves = await IdentifiersOfAsync(
            anonymous,
            "/Catalog/trainings?term=shelving&topic=Design&topic=Marketing&page=1&pageSize=50");

        shelves.Should().Contain(designId, "a training on the first ticked shelf answers (ADR 0080)");
        shelves.Should().Contain(marketingId, "so does one on the second — the shelves widen");
        shelves.Should().NotContain(leadershipId,
            "a shelf nobody ticked is still a shelf the question left out");
    }

    /// <summary>
    /// The catalogs facets, count what the term leaves standing.
    /// </summary>
    /// <remarks>
    /// The reversal ADR 0080 makes to ADR 0069, end to end: the counts used to describe the whole
    /// catalog whatever a visitor had typed. Read under a word only one training carries, the row
    /// of chips is that training's shelf and nothing else — every other topic being absent rather
    /// than zero, which is ADR 0069's promise holding over a narrower population.
    /// </remarks>
    [Fact]
    public async Task TheCatalogsFacets_CountWhatTheTermLeavesStanding()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var created = await trainer.PostAsJsonAsync(
            "/Training", TrainingRequests.Valid("Fathoming Currents", topics: ["Databases"]));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var trainingId = await created.Content.ReadFromJsonAsync<Guid>();

        (await WaitForCatalogAsync("fathoming", holds: trainingId)).Should().Contain(trainingId);

        var counted = await WaitForFacetsAsync(term: "fathoming", holds: "Databases");

        counted.Should().ContainSingle(
            "the facets answer the term, so only the shelf its one match sits on has rows to " +
            "group (ADR 0080)")
            .Which.Key.Should().Be("Databases");
    }

    /// <summary>
    /// An unknown topic among known ones, is refused at the door.
    /// </summary>
    /// <remarks>
    /// The silent failure ADR 0080 closed, over the wire: the filter became a sequence, and an
    /// attribute that judged a string and passed everything else would have let a bound collection
    /// through untouched — the boundary still there, still running, and refusing nothing.
    /// </remarks>
    [Fact]
    public async Task AnUnknownTopicAmongKnownOnes_IsRefusedAtTheDoor()
    {
        var anonymous = Factory.CreateClient();

        var page = await anonymous.GetAsync(
            "/Catalog/trainings?topic=Design&topic=Astrology&page=1&pageSize=10");

        page.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// An unknown topic, is refused at the door.
    /// </summary>
    /// <remarks>
    /// <c>[KnownTopic]</c> answers at model binding, before anything asks the index — a topic the
    /// domain does not spell names no shelf, and refusing says more than an empty page would
    /// (ADR 0069).
    /// </remarks>
    [Fact]
    public async Task AnUnknownTopic_IsRefusedAtTheDoor()
    {
        var anonymous = Factory.CreateClient();

        var page = await anonymous.GetAsync("/Catalog/trainings?topic=Astrology&page=1&pageSize=10");

        page.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// The bare catalog, answers the youngest training first, to a caller with no token.
    /// </summary>
    /// <remarks>
    /// The whole chain of ADR 0071 in one fact, read the way ADR 0074 turned it: three creations
    /// commit their facts, the index learns each training's own age through the outbox, and the
    /// address with no sort at all — the front door — walks them youngest first. The alphabet is
    /// the named alternative now, <c>?sort=title</c>, which the same page proves by asking both
    /// ways; the titles were named to disagree with the clock so that each order refutes the
    /// other. <c>?sort=newest</c> stays a valid spelling of the default.
    /// </remarks>
    [Fact]
    public async Task TheBareCatalog_AnswersTheYoungestTrainingFirst_ToACallerWithNoToken()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var oldest = await CreatedAsync(trainer, "Chronology Alpha");
        var middle = await CreatedAsync(trainer, "Chronology Beta");
        var youngest = await CreatedAsync(trainer, "Chronology Gamma");

        (await WaitForCatalogAsync("chronology", holds: oldest)).Should().Contain(oldest);
        (await WaitForCatalogAsync("chronology", holds: middle)).Should().Contain(middle);
        (await WaitForCatalogAsync("chronology", holds: youngest)).Should().Contain(youngest);

        var anonymous = Factory.CreateClient();

        var bare = await IdentifiersOfAsync(
            anonymous, "/Catalog/trainings?term=chronology&page=1&pageSize=50");
        bare.Should().ContainInOrder(youngest, middle, oldest);

        var explicitNewest = await IdentifiersOfAsync(
            anonymous, "/Catalog/trainings?term=chronology&sort=newest&page=1&pageSize=50");
        explicitNewest.Should().ContainInOrder(youngest, middle, oldest);

        var byTitle = await IdentifiersOfAsync(
            anonymous, "/Catalog/trainings?term=chronology&sort=title&page=1&pageSize=50");
        byTitle.Should().ContainInOrder(oldest, middle, youngest);
    }

    /// <summary>
    /// An unknown sort, is refused at the door.
    /// </summary>
    /// <remarks>
    /// <c>[KnownSort]</c> answers at model binding, before anything asks the index — the catalog
    /// publishes two orders, and a name outside the set is a question rather than a preference
    /// (ADR 0071).
    /// </remarks>
    [Fact]
    public async Task AnUnknownSort_IsRefusedAtTheDoor()
    {
        var anonymous = Factory.CreateClient();

        var page = await anonymous.GetAsync("/Catalog/trainings?sort=fanciest&page=1&pageSize=10");

        page.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// The catalogs pages, tile the offered list, without a row appearing twice or never.
    /// </summary>
    /// <remarks>
    /// The property ADR 0001 promises, asserted where a visitor meets it: over the anonymous
    /// endpoint, after the outbox has fed the index. The five trainings are waited in one by one
    /// first, so a short page means a wrong walk rather than an index that has not caught up.
    /// </remarks>
    [Fact]
    public async Task TheCatalogsPages_TileTheOfferedList_WithoutARowAppearingTwiceOrNever()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var expected = new List<Guid>();

        for (var index = 1; index <= 5; index++)
        {
            expected.Add(await CreatedAsync(trainer, $"Tiling Walk {index}"));
        }

        foreach (var trainingId in expected)
        {
            (await WaitForCatalogAsync("tiling", holds: trainingId)).Should().Contain(trainingId);
        }

        var anonymous = Factory.CreateClient();
        var walked = new List<Guid>();

        for (var page = 1; page <= 3; page++)
        {
            var response = await anonymous.GetAsync(
                $"/Catalog/trainings?term=tiling&page={page}&pageSize=2");
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var body = await response.Content.ReadFromJsonAsync<JsonElement>();

            body.GetProperty("totalCount").GetInt32().Should().Be(5);
            body.GetProperty("totalPages").GetInt32().Should().Be(3);
            body.GetProperty("hasNextPage").GetBoolean().Should().Be(page < 3);

            walked.AddRange(body.GetProperty("items").EnumerateArray()
                .Select(item => item.GetProperty("id").GetGuid()));
        }

        walked.Should().OnlyHaveUniqueItems("a row on two pages is the tie-break failing");
        walked.Should().BeEquivalentTo(
            expected,
            options => options,
            "a row on no page is the same failure from the other side");
    }

    /// <summary>
    /// A page past the last, however large its number, is empty and still counts.
    /// </summary>
    /// <remarks>
    /// Every training is waited in first, so the total is the catalog's and not that of an index
    /// still catching up. Six of them, because the first number wraps to the fifth one in 32-bit
    /// arithmetic.
    /// </remarks>
    [Theory]
    [InlineData(214_748_366)]
    [InlineData(int.MaxValue)]
    public async Task APagePastTheLast_HoweverLargeItsNumber_IsEmptyAndStillCounts(int number)
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        for (var index = 1; index <= 6; index++)
        {
            var trainingId = await CreatedAsync(trainer, $"Boundless Shelf {index}");
            (await WaitForCatalogAsync("boundless", holds: trainingId)).Should().Contain(trainingId);
        }

        var response = await Factory.CreateClient().GetAsync($"/Catalog/trainings?term=boundless&page={number}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        body.GetProperty("items").EnumerateArray().Should().BeEmpty();
        body.GetProperty("totalCount").GetInt32().Should().Be(6);
        body.GetProperty("page").GetInt32().Should().Be(number);
    }

    /// <summary>
    /// A page size beyond the cap, is refused rather than silently narrowed.
    /// </summary>
    /// <remarks>
    /// The bound ADR 0029 publishes, asserted on the public endpoint too: the contract is shared,
    /// and a cap enforced on one listing and forgotten on another would be two contracts wearing
    /// one name.
    /// </remarks>
    [Fact]
    public async Task APageSizeBeyondTheCap_IsRefusedRatherThanSilentlyNarrowed()
    {
        var anonymous = Factory.CreateClient();

        var refused = await anonymous.GetAsync(
            $"/Catalog/trainings?pageSize={PageRequest.MaxPageSize + 1}");

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// A search with no paging at all, answers the default page.
    /// </summary>
    /// <remarks>
    /// An unpaged call must not mean an unbounded read (ADR 0029): the absent contract binds to
    /// null and the mapping applies the defaults, which this pins over the wire rather than in a
    /// unit test's memory.
    /// </remarks>
    [Fact]
    public async Task ASearchWithNoPagingAtAll_AnswersTheDefaultPage()
    {
        var anonymous = Factory.CreateClient();

        var response = await anonymous.GetAsync("/Catalog/trainings");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        body.GetProperty("page").GetInt32().Should().Be(1);
        body.GetProperty("pageSize").GetInt32().Should().Be(PageRequest.DefaultPageSize);
    }

    /// <summary>
    /// A withdrawal delivered while an earlier fact is being indexed, still leaves the catalog.
    /// </summary>
    /// <remarks>
    /// Two workers, one per host, and the only order that hurts: the first reads the training on
    /// offer, the withdrawal commits and is delivered, then the first writes what it had read. The
    /// first is held at its save by an event, so the order is this test's and not the machine's.
    /// </remarks>
    [Fact]
    public async Task AWithdrawalDeliveredDuringAnIndexing_StillLeavesTheCatalog()
    {
        var (trainingId, trainerId) = await GivenATrainingOutOfTheIndexAsync("Overtaken Withdrawal");

        await WhileAnIndexingIsHeldAsync(trainingId, trainerId, async () =>
        {
            await using var competing = OpenContext();
            var training = await competing.Trainings.SingleAsync(
                candidate => candidate.Id == TrainingId.Create(trainingId));

            Succeed(training.Unpublish());
            await competing.SaveChangesAsync();
        },
        indexer => indexer.RemoveAsync(trainingId));

        (await EntryOfAsync(trainingId)).Should().BeNull("the training is withdrawn");
    }

    /// <summary>
    /// A suspension delivered while an earlier fact is being indexed, still hides the catalog.
    /// </summary>
    /// <remarks>The same order as the withdrawal's, about the trainer instead of the training.</remarks>
    [Fact]
    public async Task ASuspensionDeliveredDuringAnIndexing_StillHidesTheCatalog()
    {
        var (trainingId, trainerId) = await GivenATrainingOutOfTheIndexAsync("Overtaken Suspension");

        await WhileAnIndexingIsHeldAsync(trainingId, trainerId, async () =>
        {
            await using var competing = OpenContext();
            var trainer = await competing.Trainers.SingleAsync(
                candidate => candidate.Id == TrainerId.Create(trainerId));

            Succeed(SuspensionReason.Create("Repeated breaches of the content policy.")
                .Match(trainer.Suspend, Result.Failure));
            await competing.SaveChangesAsync();
        },
        indexer => indexer.HideTrainerCatalogAsync(trainerId));

        (await EntryOfAsync(trainingId))!.IsTrainerHidden.Should().BeTrue("the trainer is suspended");
    }

    /// <summary>
    /// An indexing in progress, makes the next one wait and keeps no visitor waiting.
    /// </summary>
    /// <remarks>
    /// The index holds nothing while the first operation runs, which is the case a lock on rows
    /// would miss. The contender asks for its turn without waiting, so the refusal is immediate.
    /// </remarks>
    [Fact]
    public async Task AnIndexingInProgress_MakesTheNextOneWait_AndKeepsNoVisitorWaiting()
    {
        var (trainingId, trainerId) = await GivenATrainingOutOfTheIndexAsync("Turn Taking");

        await WhileAnIndexingIsHeldAsync(trainingId, trainerId, async () =>
        {
            await using var contender = OpenContext();
            await contender.Database.OpenConnectionAsync();
            await contender.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 0");

            try
            {
                var competing = async () => await new TrainingSearchIndexer(contender).RemoveAsync(trainingId);

                (await competing.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(1222);
            }
            finally
            {
                // The connection returns to the pool, and its next user must wait like any other.
                await contender.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT -1");
                await contender.Database.CloseConnectionAsync();
            }

            (await IdentifiersOfAsync(Factory.CreateClient(), "/Catalog/trainings?term=taking&page=1&pageSize=50"))
                .Should().BeEmpty("a visitor reads what was committed before the indexing");
        });

        (await EntryOfAsync(trainingId)).Should().NotBeNull("the first indexing committed once released");
    }

    /// <summary>
    /// Creates a published training, lets the host settle its fact, then empties its entry as an
    /// earlier withdrawal would have.
    /// </summary>
    private async Task<(Guid TrainingId, Guid TrainerId)> GivenATrainingOutOfTheIndexAsync(string title)
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);
        var trainerId = (await trainer.GetFromJsonAsync<TrainerHttpResponse>("/Trainer/me"))!.Id;
        var trainingId = await CreatedAsync(trainer, title);

        (await WaitForCatalogAsync(title.Split(' ')[0], holds: trainingId)).Should().Contain(trainingId);

        await using var context = OpenContext();
        await context.Set<TrainingSearchEntry>()
            .Where(entry => entry.TrainingId == trainingId)
            .ExecuteDeleteAsync();

        return (trainingId, trainerId);
    }

    /// <summary>
    /// Holds an indexing between its read and its write while something else happens, then lets it go.
    /// </summary>
    /// <param name="trainingId">The training being indexed.</param>
    /// <param name="trainerId">Its trainer.</param>
    /// <param name="meanwhile">What happens in between, awaited to its end.</param>
    /// <param name="deliver">
    /// A second operation started in between. It is released from the wait as soon as it has either
    /// finished or asked for its turn, so neither a missing lock nor a present one can hang the test.
    /// </param>
    private async Task WhileAnIndexingIsHeldAsync(
        Guid trainingId,
        Guid trainerId,
        Func<Task> meanwhile,
        Func<TrainingSearchIndexer, Task>? deliver = null)
    {
        var gate = new HeldSave();
        var turn = new TurnAsked();

        await using var first = OpenContext(gate);
        await using var second = OpenContext(turn);

        var indexing = new TrainingSearchIndexer(first).IndexAsync(trainingId, trainerId);
        var delivery = Task.CompletedTask;

        try
        {
            // An indexing that failed before its save would never reach the gate.
            await await Task.WhenAny(gate.Reached, indexing);
            await meanwhile();

            if (deliver is not null)
            {
                delivery = deliver(new TrainingSearchIndexer(second));
                await await Task.WhenAny(turn.Asked, delivery);
            }
        }
        finally
        {
            gate.Release();
            await Task.WhenAll(indexing, delivery);
        }
    }

    /// <summary>Reads one entry of the index through a session of its own.</summary>
    private async Task<TrainingSearchEntry?> EntryOfAsync(Guid trainingId)
    {
        await using var context = OpenContext();

        return await context.Set<TrainingSearchEntry>()
            .AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.TrainingId == trainingId);
    }

    /// <summary>
    /// Opens a session on the host's database that stages no fact, so the host's own worker has
    /// nothing to deliver and cannot settle what these facts are about.
    /// </summary>
    private TrainingContext OpenContext(params IInterceptor[] interceptors)
    {
        using var scope = Factory.CreateScope();
        var connectionString = scope.ServiceProvider.GetRequiredService<TrainingContext>()
            .Database.GetConnectionString();

        return new TrainingContext(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlServer(connectionString)
            .AddInterceptors(interceptors)
            .Options);
    }

    /// <summary>Fails the test on a refusal this suite never means to provoke.</summary>
    private static void Succeed(Result result) => result.Switch(
        () => { },
        errors => throw new InvalidOperationException(string.Join(", ", errors)));

    /// <summary>Stops a save before it writes, and says when it got there.</summary>
    private sealed class HeldSave : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Reached => _reached.Task;

        public void Release() => _released.TrySetResult();

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            _reached.TrySetResult();
            await _released.Task.WaitAsync(cancellationToken);

            return result;
        }
    }

    /// <summary>Says when a session asks for its turn on the index.</summary>
    private sealed class TurnAsked : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Asked => _asked.Task;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (command.CommandText.Contains("TABLOCKX", StringComparison.Ordinal))
            {
                _asked.TrySetResult();
            }

            return ValueTask.FromResult(result);
        }
    }

    /// <summary>Creates one published training and answers its identifier.</summary>
    private static async Task<Guid> CreatedAsync(HttpClient trainer, string title)
    {
        var created = await trainer.PostAsJsonAsync("/Training", TrainingRequests.Valid(title));

        created.StatusCode.Should().Be(HttpStatusCode.Created);

        return await created.Content.ReadFromJsonAsync<Guid>();
    }

    /// <summary>The identifiers of one page, in the order the server answered them.</summary>
    private static async Task<IReadOnlyList<Guid>> IdentifiersOfAsync(HttpClient client, string address)
    {
        var response = await client.GetAsync(address);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        return [.. body.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())];
    }

    /// <summary>
    /// Polls the facets until they hold — or stop holding — a topic, and answers what was last read.
    /// </summary>
    /// <param name="holds">The topic to wait for, or <see langword="null"/>.</param>
    /// <param name="holdsNot">The topic to wait out, or <see langword="null"/>.</param>
    /// <param name="term">
    /// The term to count under, or <see langword="null"/> for the whole catalog. The endpoint takes
    /// one since ADR 0080, and a caller that gives none asks exactly what every caller asked before.
    /// </param>
    private async Task<IReadOnlyDictionary<string, int>> WaitForFacetsAsync(
        string? holds = null,
        string? holdsNot = null,
        string? term = null)
    {
        var timeout = TimeSpan.FromSeconds(15);
        var started = DateTime.UtcNow;
        var anonymous = Factory.CreateClient();
        var address = term is null ? "/Catalog/topics" : $"/Catalog/topics?term={term}";
        IReadOnlyDictionary<string, int> lastSeen = new Dictionary<string, int>();

        while (DateTime.UtcNow - started < timeout)
        {
            var response = await anonymous.GetAsync(address);
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            lastSeen = body.GetProperty("topics").EnumerateArray().ToDictionary(
                facet => facet.GetProperty("topic").GetString()!,
                facet => facet.GetProperty("offeredCount").GetInt32());

            if ((holds is null || lastSeen.ContainsKey(holds))
                && (holdsNot is null || !lastSeen.ContainsKey(holdsNot)))
            {
                return lastSeen;
            }

            await Task.Delay(100);
        }

        return lastSeen;
    }

    /// <summary>
    /// Polls the public catalog until it holds — or stops holding — the training, and answers the
    /// identifiers of the page it last read.
    /// </summary>
    /// <remarks>
    /// Exactly one of the two expectations is given by each caller; the other is
    /// <see langword="null"/>. Answering the page rather than a boolean is what lets the caller
    /// assert in its own words and read a useful failure when the index never converged.
    /// </remarks>
    private async Task<IReadOnlyList<Guid>> WaitForCatalogAsync(
        string term,
        Guid? holds = null,
        Guid? holdsNot = null)
    {
        var timeout = TimeSpan.FromSeconds(15);
        var started = DateTime.UtcNow;
        var anonymous = Factory.CreateClient();
        IReadOnlyList<Guid> lastSeen = [];

        while (DateTime.UtcNow - started < timeout)
        {
            var page = await anonymous.GetAsync($"/Catalog/trainings?term={term}&page=1&pageSize=50");
            page.StatusCode.Should().Be(HttpStatusCode.OK);

            var body = await page.Content.ReadFromJsonAsync<JsonElement>();
            lastSeen = [.. body.GetProperty("items").EnumerateArray()
                .Select(item => item.GetProperty("id").GetGuid())];

            if ((holds is null || lastSeen.Contains(holds.Value))
                && (holdsNot is null || !lastSeen.Contains(holdsNot.Value)))
            {
                return lastSeen;
            }

            await Task.Delay(100);
        }

        return lastSeen;
    }
}
