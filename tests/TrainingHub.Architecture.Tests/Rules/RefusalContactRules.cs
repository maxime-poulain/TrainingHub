using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Application.Catalog;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Projections;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What keeps a refused participant from being linked to a page that does not exist.
/// </summary>
/// <remarks>
/// A refusal is told in two places, a notice and the participant's own enrollments, and both link to
/// the trainer's public page (ADR 0147, ADR 0208). Two things would break the link and still compile:
/// one of the two telling the refusal without asking whether the page exists, and an answer read
/// somewhere the page does not read, which would agree with it most of the time.
/// </remarks>
public sealed class RefusalContactRules
{
    /// <summary>
    /// A refused participant is given the way to write to the trainer only after the Catalog said
    /// that the trainer has a public page.
    /// </summary>
    /// <remarks>
    /// Read off the compiled bodies (<see cref="CompiledCalls"/>) and the types of the infrastructure.
    /// The adapter that serves the page through <see cref="ICatalogDetailQuery"/> is the one that
    /// answers <see cref="ITrainerPublicPageQuery"/>. The notice's consumer and
    /// <see cref="EnrollmentSessionProjections"/>, which both stacks read through, ask that question.
    /// Nothing else composes the notice, and nothing else names the trainer on a participant's read.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0208",
        "a refused participant is given the way to write to the trainer only while that trainer has a public page, and the Catalog alone says whether they have one")]
    public void ARefusedParticipant_IsLinkedToTheTrainer_OnlyAfterTheCatalogSaidThePageExists()
    {
        var consumer = typeof(NotifyParticipantWhenEnrollmentRefusedIntegrationEventHandler).FullName;
        var projections = typeof(EnrollmentSessionProjections).FullName;
        var question = $"{nameof(ITrainerPublicPageQuery)}.{nameof(ITrainerPublicPageQuery.FindWithPublicPageAsync)}";

        var pages = AdaptersOf(typeof(ICatalogDetailQuery))
            .Selected($"adapter answering {nameof(ICatalogDetailQuery)}");
        var answers = AdaptersOf(typeof(ITrainerPublicPageQuery))
            .Selected($"adapter answering {nameof(ITrainerPublicPageQuery)}");
        var asked = OwnersCalling(nameof(ITrainerPublicPageQuery), nameof(ITrainerPublicPageQuery.FindWithPublicPageAsync));
        var composed = OwnersCalling(nameof(INotificationComposer), nameof(INotificationComposer.EnrollmentRefused))
            .Selected($"caller of {nameof(INotificationComposer)}.{nameof(INotificationComposer.EnrollmentRefused)}");
        var named = OwnersCalling(nameof(EnrollmentDto), $"set_{nameof(EnrollmentDto.RefusedByTrainerId)}")
            .Selected($"writer of {nameof(EnrollmentDto)}.{nameof(EnrollmentDto.RefusedByTrainerId)}");

        var answeredApart = answers
            .Except(pages)
            .Select(adapter =>
                $"{adapter} answers {nameof(ITrainerPublicPageQuery)} and does not serve the page. A second " +
                "definition of who has a public page would link a participant to a page that is not found, " +
                "or keep from them one that is (ADR 0208)");

        var toldWithoutAsking = new[] { consumer, projections }
            .Except(asked)
            .Select(teller =>
                $"{teller} tells a participant of a refusal without asking {question}, so the link to the " +
                "trainer would lead nowhere once nothing of theirs is on offer (ADR 0208)");

        var composedElsewhere = composed
            .Except([consumer])
            .Select(caller =>
                $"{caller} composes the notice of a refusal. Only {consumer} does, once it has asked whether " +
                "the trainer has a public page (ADR 0208)");

        var namedElsewhere = named
            .Except([projections])
            .Select(caller =>
                $"{caller} names the trainer who refused on a participant's read. Only {projections} does, " +
                "for both stacks, once it has asked whether that trainer has a public page (ADR 0208)");

        answeredApart
            .Concat(toldWithoutAsking)
            .Concat(composedElsewhere)
            .Concat(namedElsewhere)
            .ShouldHold();
    }

    private static IEnumerable<string> AdaptersOf(Type port)
        => Solution.Infrastructures
            .Concat(Solution.CqrsInfrastructures)
            .DeclaredTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && port.IsAssignableFrom(type))
            .Select(type => type.FullName!);

    // The types whose compiled bodies call the named member, each once.
    private static IReadOnlyList<string> OwnersCalling(string type, string member)
        => [.. CompiledCalls.To(Solution.Backend, type, member).Select(caller => caller.Owner).Distinct()];
}
