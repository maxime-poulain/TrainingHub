using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Search;
using Xunit;

namespace TrainingHub.Shared.Catalog.Infrastructure.Tests.Search;

/// <summary>
/// What the four operations of the search port do now that something is behind them.
/// </summary>
/// <remarks>
/// Every caller is an outbox consumer reading a committed fact that a lapsed lease may deliver
/// again (ADR 0025, ADR 0034), so "safe to run twice" is asserted rather than assumed — for the
/// upsert, for the removal and for both halves of the sanction.
/// </remarks>
public sealed class TrainingSearchIndexerTests : SearchIndexTest
{
    /// <summary>
    /// Index async, a published training, writes it with the words of its title.
    /// </summary>
    /// <remarks>
    /// The tokens are what make this an index rather than a copy, so they are the assertion. The
    /// entry's own visibility columns are asserted with them, because an entry written invisible
    /// would be an index nobody could tell from an empty one.
    /// </remarks>
    [Fact]
    public async Task IndexAsync_APublishedTraining_WritesItWithTheWordsOfItsTitle()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "Domain Driven Design");

        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);

        var entry = await EntryOfAsync(training.Id.Value);

        entry.Should().NotBeNull();
        entry.Title.Should().Be("Domain Driven Design");
        entry.TrainerId.Should().Be(trainer.Id.Value);
        entry.IsPublished.Should().BeTrue();
        entry.IsTrainerHidden.Should().BeFalse();
        entry.Terms.Select(term => term.Term).Should().BeEquivalentTo("DOMAIN", "DRIVEN", "DESIGN");
    }

    /// <summary>
    /// Index async, a published training, writes its first publication beside the title.
    /// </summary>
    /// <remarks>
    /// The column the "newest" order sorts on (ADR 0071), and the property that matters is whose
    /// instant it is: the training's <c>FirstPublishedOn</c>, not the indexer's clock — this adapter
    /// reads no clock at all, so a replay rewrites the same instant rather than a new one — and not
    /// the creation, which a draft may leave months behind (ADR 0226).
    /// </remarks>
    [Fact]
    public async Task IndexAsync_APublishedTraining_WritesItsFirstPublicationBesideTheTitle()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "Aging Gracefully");

        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);

        var entry = await EntryOfAsync(training.Id.Value);

        entry.Should().NotBeNull();
        entry.FirstPublishedOnUtc.Should().Be(training.FirstPublishedOn!.Value.UtcDateTime,
            "the date is a fact about the training, read back from the write model");
        entry.FirstPublishedOnUtc.Should().NotBe(training.CreatedOn, "it is not the creation");
    }

    /// <summary>
    /// Index async, an unpublished training, writes it out of public view.
    /// </summary>
    /// <remarks>
    /// A creation is announced and indexed before anybody publishes anything, so the index holds
    /// entries that are not on offer. Composing visibility at write time is what lets it: the row
    /// exists, and the reader is the one that refuses to serve it.
    /// </remarks>
    [Fact]
    public async Task IndexAsync_AnUnpublishedTraining_WritesItOutOfPublicView()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "Not Yet Offered", published: false);

        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);

        var entry = await EntryOfAsync(training.Id.Value);

        entry.Should().NotBeNull();
        entry.IsPublished.Should().BeFalse();
    }

    /// <summary>
    /// Index async, a draft nobody ever published, writes it out of public view and without a date.
    /// </summary>
    /// <remarks>
    /// The creation of a draft is announced like any other, so the indexer meets a training that
    /// has a title and neither a topic nor a first publication (ADR 0226).
    /// </remarks>
    [Fact]
    public async Task IndexAsync_ADraftNeverPublished_WritesItOutOfPublicViewAndWithoutADate()
    {
        var trainer = await GivenTrainerAsync();
        var draft = await GivenDraftAsync(trainer, "Docker basics");

        await Indexer.IndexAsync(draft.Id.Value, trainer.Id.Value);

        var entry = await EntryOfAsync(draft.Id.Value);

        entry.Should().NotBeNull();
        entry.IsPublished.Should().BeFalse();
        entry.FirstPublishedOnUtc.Should().BeNull();
        entry.Topics.Should().BeEmpty();
    }

    /// <summary>
    /// Index async, a training whose owner is suspended, writes it hidden.
    /// </summary>
    /// <remarks>
    /// The reason the read-back takes the trainer as well as the training: a transfer can hand a
    /// training to a suspended trainer, and an entry that inherited nothing would put a sanctioned
    /// catalog back in front of the public one training at a time.
    /// </remarks>
    [Fact]
    public async Task IndexAsync_ATrainingWhoseOwnerIsSuspended_WritesItHidden()
    {
        var trainer = await GivenTrainerAsync(suspended: true);
        var training = await GivenTrainingAsync(trainer, "Under Sanction");

        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);

        var entry = await EntryOfAsync(training.Id.Value);

        entry.Should().NotBeNull();
        entry.IsTrainerHidden.Should().BeTrue();
    }

    /// <summary>
    /// Index async, the same fact twice, converges on one entry.
    /// </summary>
    /// <remarks>
    /// The property ADR 0024 relies on when it calls the index pair idempotent, and the one a
    /// composite key would turn into a failed insert rather than a duplicate: re-indexing rewrites
    /// the tokens instead of adding them.
    /// </remarks>
    [Fact]
    public async Task IndexAsync_TheSameFactTwice_ConvergesOnOneEntry()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "Event Storming");

        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);
        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);

        Context.ChangeTracker.Clear();

        (await Context.Set<TrainingSearchEntry>().CountAsync()).Should().Be(1);
        (await Context.Set<TrainingSearchTerm>().CountAsync()).Should().Be(2);
        (await Context.Set<TrainingSearchTopic>().CountAsync()).Should().Be(1,
            "the topics are rewritten with the tokens, never appended (ADR 0069)");
    }

    /// <summary>
    /// Index async, a training with topics, files it under each of them.
    /// </summary>
    /// <remarks>
    /// The browse half of the document (ADR 0069): the names stored are the domain's canonical
    /// ones, read from the write model in the same projection as the title, so a facet needs no
    /// translation on the way out.
    /// </remarks>
    [Fact]
    public async Task IndexAsync_ATrainingWithTopics_FilesItUnderEachOfThem()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(
            trainer, "Crossing Shelves", topics: ["Programming", "Design"]);

        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);

        var entry = await EntryOfAsync(training.Id.Value);

        entry.Should().NotBeNull();
        entry.Topics.Select(topic => topic.Topic)
            .Should().BeEquivalentTo("Programming", "Design");
    }

    /// <summary>
    /// Index async, a training the write model no longer holds, writes nothing.
    /// </summary>
    /// <remarks>
    /// The ordering a delivery ledger cannot rule out: a creation redelivered after the deletion
    /// has already been consumed. Inventing an entry here would race a training back into the
    /// catalog after it was deleted, which is the defect ADR 0050 closed from the other end.
    /// </remarks>
    [Fact]
    public async Task IndexAsync_ATrainingTheWriteModelNoLongerHolds_WritesNothing()
    {
        var trainer = await GivenTrainerAsync();
        var gone = Guid.NewGuid();

        await Indexer.IndexAsync(gone, trainer.Id.Value);

        (await EntryOfAsync(gone)).Should().BeNull();
    }

    /// <summary>
    /// Remove async, an indexed training, takes its words with it.
    /// </summary>
    /// <remarks>
    /// Through the cascading foreign key rather than through the tracker, so the tokens cannot
    /// outlive the entry that named them — the shape the outbox's ledger already rides (ADR 0034).
    /// </remarks>
    [Fact]
    public async Task RemoveAsync_AnIndexedTraining_TakesItsWordsWithIt()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "Withdrawn Soon");

        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);
        await UnpublishAsync(training);
        await Indexer.RemoveAsync(training.Id.Value);

        Context.ChangeTracker.Clear();

        (await EntryOfAsync(training.Id.Value)).Should().BeNull();
        (await Context.Set<TrainingSearchTerm>().CountAsync()).Should().Be(0);
        (await Context.Set<TrainingSearchTopic>().CountAsync()).Should().Be(0,
            "the topics ride the same cascading foreign key as the tokens (ADR 0069)");
    }

    /// <summary>
    /// Remove async, a training the index never held, is not an error.
    /// </summary>
    /// <remarks>
    /// The port promises it, because a withdrawal and a deletion are separate facts that can both
    /// reach the index for the same training.
    /// </remarks>
    [Fact]
    public async Task RemoveAsync_ATrainingTheIndexNeverHeld_IsNotAnError()
    {
        var removing = async () => await Indexer.RemoveAsync(Guid.NewGuid());

        await removing.Should().NotThrowAsync();
    }

    /// <summary>
    /// Hide trainer catalog async, a trainer with several trainings, hides all of them and
    /// forgets none.
    /// </summary>
    /// <remarks>
    /// The promise ADR 0056 made on behalf of a real adapter: one call about a trainer, and each
    /// training's own publication untouched. The second half is the one worth asserting — a hiding
    /// that also cleared <c>IsPublished</c> would pass every visibility assertion and lose the
    /// catalog at the lifting.
    /// </remarks>
    [Fact]
    public async Task HideTrainerCatalogAsync_ATrainerWithSeveralTrainings_HidesAllOfThemAndForgetsNone()
    {
        var trainer = await GivenTrainerAsync();
        var offered = await GivenTrainingAsync(trainer, "First Offer");
        var withdrawn = await GivenTrainingAsync(trainer, "Second Offer", published: false);

        await Indexer.IndexAsync(offered.Id.Value, trainer.Id.Value);
        await Indexer.IndexAsync(withdrawn.Id.Value, trainer.Id.Value);

        await SuspendAsync(trainer);
        await Indexer.HideTrainerCatalogAsync(trainer.Id.Value);

        (await EntryOfAsync(offered.Id.Value))!.IsTrainerHidden.Should().BeTrue();
        (await EntryOfAsync(offered.Id.Value))!.IsPublished.Should().BeTrue();
        (await EntryOfAsync(withdrawn.Id.Value))!.IsTrainerHidden.Should().BeTrue();
        (await EntryOfAsync(withdrawn.Id.Value))!.IsPublished.Should().BeFalse();
    }

    /// <summary>
    /// Show trainer catalog async, after a hiding, puts back what was published and nothing else.
    /// </summary>
    /// <remarks>
    /// The whole argument for hiding rather than removing: the lifting costs one call and restores
    /// exactly what was on offer, never what was merely written (ADR 0056).
    /// </remarks>
    [Fact]
    public async Task ShowTrainerCatalogAsync_AfterAHiding_PutsBackWhatWasPublishedAndNothingElse()
    {
        var trainer = await GivenTrainerAsync();
        var offered = await GivenTrainingAsync(trainer, "First Offer");
        var withdrawn = await GivenTrainingAsync(trainer, "Second Offer", published: false);

        await Indexer.IndexAsync(offered.Id.Value, trainer.Id.Value);
        await Indexer.IndexAsync(withdrawn.Id.Value, trainer.Id.Value);

        await SuspendAsync(trainer);
        await Indexer.HideTrainerCatalogAsync(trainer.Id.Value);
        await ReinstateAsync(trainer);
        await Indexer.ShowTrainerCatalogAsync(trainer.Id.Value);

        (await EntryOfAsync(offered.Id.Value))!.IsTrainerHidden.Should().BeFalse();
        (await EntryOfAsync(offered.Id.Value))!.IsPublished.Should().BeTrue();
        (await EntryOfAsync(withdrawn.Id.Value))!.IsPublished.Should().BeFalse();
    }

    /// <summary>
    /// Hide trainer catalog async, a trainer the index never heard of, is not an error.
    /// </summary>
    [Fact]
    public async Task HideTrainerCatalogAsync_ATrainerTheIndexNeverHeardOf_IsNotAnError()
    {
        var hiding = async () => await Indexer.HideTrainerCatalogAsync(Guid.NewGuid());

        await hiding.Should().NotThrowAsync();
    }

    /// <summary>
    /// Index async, an empty identifier, writes nothing rather than throwing.
    /// </summary>
    /// <remarks>
    /// The typed identifiers refuse <see cref="Guid.Empty"/>, and this adapter runs after a commit
    /// rather than behind the validation pipeline that turns a malformed request into a <c>400</c>.
    /// The same trap <c>TrainingOwnerQuery</c> met, answered the same way.
    /// </remarks>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IndexAsync_AnEmptyIdentifier_WritesNothingRatherThanThrowing(bool trainingIsEmpty)
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "Well Formed");

        var indexing = async () => await Indexer.IndexAsync(
            trainingIsEmpty ? Guid.Empty : training.Id.Value,
            trainingIsEmpty ? trainer.Id.Value : Guid.Empty);

        await indexing.Should().NotThrowAsync();

        (await EntryOfAsync(training.Id.Value)).Should().BeNull();
    }

    /// <summary>
    /// Remove async, a training published again since, keeps it in the catalog.
    /// </summary>
    /// <remarks>
    /// Delivery is at least once and in no promised order (ADR 0025), so the removal of an earlier
    /// withdrawal can arrive after the publication that undid it. The training is on offer now, and
    /// that is what the index says.
    /// </remarks>
    [Fact]
    public async Task RemoveAsync_ATrainingPublishedAgainSince_KeepsItInTheCatalog()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "Published Again");

        await UnpublishAsync(training);
        await PublishAsync(training);
        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);
        await Indexer.RemoveAsync(training.Id.Value);

        (await EntryOfAsync(training.Id.Value)).Should().NotBeNull("the training is published now");
    }

    /// <summary>
    /// Remove async, a withholding delivered after the release and the publication, keeps the training.
    /// </summary>
    [Fact]
    public async Task RemoveAsync_AWithholdingReleasedAndPublishedSince_KeepsItInTheCatalog()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "Released Since");
        var reason = WithholdingReason.Create("Under review.").ShouldBeSuccess();

        await ChangeAsync(training, stored => Task.FromResult(stored.Withhold(reason)));
        await ChangeAsync(training, stored => Task.FromResult(stored.Release()));
        await PublishAsync(training);
        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);
        await Indexer.RemoveAsync(training.Id.Value);

        (await EntryOfAsync(training.Id.Value)).Should().NotBeNull("the training is published now");
    }

    /// <summary>
    /// Hide trainer catalog async, a trainer reinstated since, keeps the catalog in public view.
    /// </summary>
    [Fact]
    public async Task HideTrainerCatalogAsync_ATrainerReinstatedSince_KeepsTheCatalogInPublicView()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "Back In Standing");

        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);
        await SuspendAsync(trainer);
        await ReinstateAsync(trainer);
        await Indexer.ShowTrainerCatalogAsync(trainer.Id.Value);
        await Indexer.HideTrainerCatalogAsync(trainer.Id.Value);

        (await EntryOfAsync(training.Id.Value))!.IsTrainerHidden.Should().BeFalse("the trainer is active now");
    }

    /// <summary>
    /// Show trainer catalog async, a trainer suspended again since, keeps the catalog hidden.
    /// </summary>
    [Fact]
    public async Task ShowTrainerCatalogAsync_ATrainerSuspendedAgainSince_KeepsTheCatalogHidden()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "Suspended Again");

        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);
        await SuspendAsync(trainer);
        await Indexer.HideTrainerCatalogAsync(trainer.Id.Value);
        await Indexer.ShowTrainerCatalogAsync(trainer.Id.Value);

        (await EntryOfAsync(training.Id.Value))!.IsTrainerHidden.Should().BeTrue("the trainer is suspended now");
    }

    /// <summary>
    /// Show trainer catalog async, a trainer erased since, shows nothing.
    /// </summary>
    /// <remarks>
    /// An erased account leaves no trainer row. Nobody is in good standing there, so an entry that
    /// has not been removed yet stays out of public view (ADR 0085).
    /// </remarks>
    [Fact]
    public async Task ShowTrainerCatalogAsync_ATrainerErasedSince_ShowsNothing()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "Erased Since");

        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);
        await Context.Trainings.Where(candidate => candidate.Id == training.Id).ExecuteDeleteAsync();
        await Context.Trainers.Where(candidate => candidate.Id == trainer.Id).ExecuteDeleteAsync();
        await Indexer.ShowTrainerCatalogAsync(trainer.Id.Value);

        (await EntryOfAsync(training.Id.Value))!.IsTrainerHidden.Should().BeTrue("the trainer no longer exists");
    }

    /// <summary>
    /// Index async, a fact naming a former owner, files the training under its current one.
    /// </summary>
    /// <remarks>
    /// An edit announced before a transfer can be delivered after it. The recipient is suspended
    /// here, so filing the entry under the former owner would also put it back in public view.
    /// </remarks>
    [Fact]
    public async Task IndexAsync_AFactNamingAFormerOwner_FilesTheTrainingUnderItsCurrentOne()
    {
        var former = await GivenTrainerAsync();
        var current = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(former, "Handed Over");
        var ports = new TrainingBuilder();

        await ChangeAsync(training, stored => TrainingTransferDomainService.TransferAsync(
            stored,
            current.Id,
            ports.CreateTrainingCounterMock().Object,
            ports.CreateTitleCheckerMock().Object,
            ports.CreateTrainerStandingMock().Object,
            ports.CreateTrainerVerificationMock().Object));
        await SuspendAsync(current);

        await Indexer.IndexAsync(training.Id.Value, former.Id.Value);

        var entry = await EntryOfAsync(training.Id.Value);

        entry.Should().NotBeNull();
        entry.TrainerId.Should().Be(current.Id.Value);
        entry.IsTrainerHidden.Should().BeTrue("the current owner is suspended");
    }

    /// <summary>
    /// A suspension and a withholding together, are undone one at a time.
    /// </summary>
    [Fact]
    public async Task ASuspensionAndAWithholding_AreUndoneOneAtATime()
    {
        var trainer = await GivenTrainerAsync();
        var withheld = await GivenTrainingAsync(trainer, "Withheld Meanwhile");
        var kept = await GivenTrainingAsync(trainer, "Kept Meanwhile");
        var reason = WithholdingReason.Create("Under review.").ShouldBeSuccess();

        await Indexer.IndexAsync(withheld.Id.Value, trainer.Id.Value);
        await Indexer.IndexAsync(kept.Id.Value, trainer.Id.Value);
        await SuspendAsync(trainer);
        await ChangeAsync(withheld, stored => Task.FromResult(stored.Withhold(reason)));
        await ReinstateAsync(trainer);

        // The withholding overtakes the two sanctions about the trainer.
        await Indexer.RemoveAsync(withheld.Id.Value);
        await Indexer.ShowTrainerCatalogAsync(trainer.Id.Value);
        await Indexer.HideTrainerCatalogAsync(trainer.Id.Value);

        (await EntryOfAsync(withheld.Id.Value)).Should().BeNull("the training is withheld");
        (await EntryOfAsync(kept.Id.Value))!.IsTrainerHidden.Should().BeFalse("the trainer is active");
    }

    /// <summary>
    /// Index async, after a removal in the same session, writes the training again.
    /// </summary>
    /// <remarks>
    /// The session outlives each operation, so a creation, a withdrawal and a publication can reach
    /// the index with nothing cleared between them.
    /// </remarks>
    [Fact]
    public async Task IndexAsync_AfterARemovalInTheSameSession_WritesTheTrainingAgain()
    {
        var trainer = await GivenTrainerAsync();
        var training = await GivenTrainingAsync(trainer, "One Batch");

        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);
        await UnpublishAsync(training);
        await Indexer.RemoveAsync(training.Id.Value);
        await PublishAsync(training);
        await Indexer.IndexAsync(training.Id.Value, trainer.Id.Value);

        var entry = await EntryOfAsync(training.Id.Value);

        entry.Should().NotBeNull();
        entry.IsPublished.Should().BeTrue();
        entry.Terms.Select(term => term.Term).Should().BeEquivalentTo("ONE", "BATCH");
    }

    /// <summary>
    /// The removal, the hiding and the showing, of an empty identifier, are not errors.
    /// </summary>
    [Fact]
    public async Task RemovingHidingOrShowing_AnEmptyIdentifier_IsNotAnError()
    {
        var operating = async () =>
        {
            await Indexer.RemoveAsync(Guid.Empty);
            await Indexer.HideTrainerCatalogAsync(Guid.Empty);
            await Indexer.ShowTrainerCatalogAsync(Guid.Empty);
        };

        await operating.Should().NotThrowAsync();
    }
}
