using System.Reflection;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What keeps a withholding said to the participants of a training, and its reason unsaid.
/// </summary>
/// <remarks>
/// A participant is told that the administration withholds their training, and never why
/// (ADR 0187). The reason is written to the training's owner (ADR 0052), and it travels on the fact
/// Scheduling hears. Four changes would hand it to a participant and still compile: a consumer of
/// Scheduling reading it off the fact, a question of the offer port answering text, the fact
/// that announces a kept session carrying more than the session, and a member's read gaining a
/// field for it. A fifth would silence the notice again: a consumer that withdraws around the step
/// that stages it.
/// </remarks>
public sealed class WithheldTrainingRules
{
    // Internal to Scheduling's application layer, so it is named rather than referenced.
    private const string Decisions = "TrainingHub.Shared.Scheduling.Application.Changes.SessionDecisions";
    private const string ReversibleStep = "WithdrawTrainingReversiblyAsync";

    private const string IsWithheld = nameof(EnrollmentSessionHttpResponse.TrainingIsWithheld);

    /// <summary>
    /// A withholding reaches the participants as the notice of a kept session and as one word on
    /// their own enrollments, and its reason reaches neither.
    /// </summary>
    /// <remarks>
    /// Read off the compiled bodies (<see cref="CompiledCalls"/>) and the public members of the
    /// backend. The two consumers of a training's reversible withdrawal go through the one step
    /// that stages <see cref="TrainingSessionMaintainedIntegrationEvent"/>, and nothing else calls
    /// it. That fact declares the session's identifier and nothing more.
    /// <see cref="SendWithholdingNoticeWhenTrainingWithheldIntegrationEventHandler"/> alone reads
    /// <see cref="TrainingWithheldIntegrationEvent.Reason"/>. Every question of
    /// <see cref="ITrainingOfferQuery"/> answers yes or no, or identifiers. And the member's read
    /// says of a training its identifier, its title, whether it is on offer and whether it is
    /// withheld, the last as a yes or a no.
    /// <para>
    /// A record reads its own properties to print and to deconstruct itself, so the fact is no
    /// reader of its own reason here.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0187",
        "a participant is told that the administration withholds their training, and never why")]
    public void AParticipant_IsToldThatTheirTrainingIsWithheld_AndNeverWhy()
    {
        var step = $"{Decisions}.{ReversibleStep}";
        string[] reversibleConsumers =
        [
            $"{typeof(WithdrawSessionsWhenTrainingUnpublishedIntegrationEventHandler).FullName}." +
                nameof(WithdrawSessionsWhenTrainingUnpublishedIntegrationEventHandler.HandleAsync),
            $"{typeof(WithdrawSessionsWhenTrainingWithheldIntegrationEventHandler).FullName}." +
                nameof(WithdrawSessionsWhenTrainingWithheldIntegrationEventHandler.HandleAsync)
        ];
        var ownersNotice =
            $"{typeof(SendWithholdingNoticeWhenTrainingWithheldIntegrationEventHandler).FullName}." +
            nameof(SendWithholdingNoticeWhenTrainingWithheldIntegrationEventHandler.HandleAsync);
        string[] saidOfATraining =
        [
            nameof(EnrollmentSessionHttpResponse.TrainingId),
            nameof(EnrollmentSessionHttpResponse.TrainingTitle),
            nameof(EnrollmentSessionHttpResponse.TrainingIsOnOffer),
            IsWithheld
        ];
        Type[] memberReads = [typeof(EnrollmentSessionDto), typeof(EnrollmentSessionHttpResponse)];
        Type[] answersOfTheOffer = [typeof(Task<bool>), typeof(Task<IReadOnlySet<Guid>>)];

        var withdrawn = CallersOf("SessionDecisions", ReversibleStep)
            .Selected($"caller of {step}");
        var announced = typeof(TrainingSessionMaintainedIntegrationEvent)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(property => property.Name)
            .Selected($"property of {nameof(TrainingSessionMaintainedIntegrationEvent)}");
        var readers = CallersOf(nameof(TrainingWithheldIntegrationEvent), $"get_{nameof(TrainingWithheldIntegrationEvent.Reason)}")
            .Where(caller => !caller.StartsWith($"{typeof(TrainingWithheldIntegrationEvent).FullName}.", StringComparison.Ordinal))
            .Selected($"reader of {nameof(TrainingWithheldIntegrationEvent)}.{nameof(TrainingWithheldIntegrationEvent.Reason)}");
        var questions = typeof(ITrainingOfferQuery).GetMethods()
            .Selected($"question of {nameof(ITrainingOfferQuery)}");
        var said = memberReads
            .SelectMany(read => read.GetProperties().Select(property => (Read: read, Property: property)))
            .Selected("property of a member's read of the session they enrolled in");

        var withdrawnAroundTheStep = reversibleConsumers
            .Except(withdrawn)
            .Select(consumer =>
                $"{consumer} does not go through {step}, where a session first kept for its participants " +
                "is announced to them, so one reversible withdrawal of a training would be told and the other not (ADR 0187)");

        var withdrawnElsewhere = withdrawn
            .Except(reversibleConsumers)
            .Select(caller =>
                $"{caller} goes through {step}. Only an unpublished training and a withheld one are " +
                "withdrawn reversibly, and a third caller would write to participants about something " +
                "no record decided to tell them (ADR 0187)");

        var announcedWithMore = announced
            .Except([nameof(TrainingSessionMaintainedIntegrationEvent.TrainingSessionId)])
            .Select(property =>
                $"{nameof(TrainingSessionMaintainedIntegrationEvent)} carries {property}. The fact names the " +
                "session and nothing else: why its training left the catalog is not said to participants (ADR 0187)");

        var readElsewhere = readers
            .Except([ownersNotice])
            .Select(caller =>
                $"{caller} reads why a training was withheld. The reason is written to the training's owner, " +
                $"by {ownersNotice}, and nothing else reads it off the fact (ADR 0187)");

        var answeredWithMore = questions
            .Where(question => !answersOfTheOffer.Contains(question.ReturnType))
            .Select(question =>
                $"{nameof(ITrainingOfferQuery)}.{question.Name} answers {question.ReturnType.Name}. A question " +
                "about the offer answers yes or no, or identifiers, so that it cannot carry the reason a " +
                "training is withheld for (ADR 0187)");

        var saidBeyondTheFour = said
            .Where(entry => entry.Property.Name.StartsWith("Training", StringComparison.Ordinal)
                || entry.Property.Name.Contains("Withh", StringComparison.OrdinalIgnoreCase))
            .Where(entry => !saidOfATraining.Contains(entry.Property.Name))
            .Select(entry =>
                $"{entry.Read.FullName} carries {entry.Property.Name}. A member's read says of a training its " +
                "identifier, its title, whether it is on offer and whether it is withheld, and never why (ADR 0187)");

        var notSaid = memberReads
            .SelectMany(read => saidOfATraining
                .Except(read.GetProperties().Select(property => property.Name))
                .Select(missing =>
                    $"{read.FullName} does not carry {missing}, so the participant would not read it on " +
                    "their own enrollment (ADR 0187)"));

        var saidAsMoreThanYesOrNo = said
            .Where(entry => entry.Property.Name == IsWithheld && entry.Property.PropertyType != typeof(bool))
            .Select(entry =>
                $"{entry.Read.FullName}.{IsWithheld} is a {entry.Property.PropertyType.Name}. The participant is " +
                "told that the training is withheld, as a yes or a no, and nothing a reason could ride on (ADR 0187)");

        withdrawnAroundTheStep
            .Concat(withdrawnElsewhere)
            .Concat(announcedWithMore)
            .Concat(readElsewhere)
            .Concat(answeredWithMore)
            .Concat(saidBeyondTheFour)
            .Concat(notSaid)
            .Concat(saidAsMoreThanYesOrNo)
            .ShouldHold();
    }

    // Who calls the named member, as "Owner.Method", read off the compiled bodies of the backend.
    private static IEnumerable<string> CallersOf(string type, string member)
        => CompiledCalls.To(Solution.Backend, type, member).Select(caller => $"{caller.Owner}.{caller.Name}");
}
