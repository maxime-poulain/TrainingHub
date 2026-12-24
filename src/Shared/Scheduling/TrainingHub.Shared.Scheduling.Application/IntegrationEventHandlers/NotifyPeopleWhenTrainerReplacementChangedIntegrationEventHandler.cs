using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Keep invitations private until a change is confirmed or a postponement is due.</summary>
public sealed class NotifyPeopleWhenTrainerReplacementChangedIntegrationEventHandler(
    IParticipantAccountQuery accounts,
    ITrainerAccountQuery trainers,
    ITrainingTitleQuery titles,
    INotificationComposer composer,
    IEmailSender sender)
    : IIntegrationEventHandler<TrainerReplacementChangedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyPeopleOfTrainerReplacement";

    /// <inheritdoc />
    public async Task HandleAsync(TrainerReplacementChangedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var recipients = new List<ParticipantAccountDto>();
        var title = await titles.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        var outcome = integrationEvent.Outcome;
        if (outcome is "Accepted" or "Postponed" or "Unavailable" or "TakenBack" or "ReturnAccepted" or "GivenUp")
        {
            await IncludeTrainerAsync(integrationEvent.OwnerId);
        }

        if (outcome is not ("Pending" or "Withdrawn" or "ReturnRequested" or "ReturnWithdrawn") && integrationEvent.RequestedBy is Guid requester
            && await accounts.GetByParticipantIdAsync(requester, cancellationToken) is { } member)
        {
            recipients.Add(member);
        }

        // A trainer who takes the absence back also ends the invitation left to them, and is told once.
        var leftToTheTrainer = outcome == "Withdrawn" && integrationEvent.CandidateId == integrationEvent.OwnerId;
        if (!leftToTheTrainer && outcome is "Pending" or "Accepted" or "Withdrawn" or "ReturnRequested" or "ReturnAccepted" or "ReturnWithdrawn"
            && integrationEvent.CandidateId is Guid colleague)
        {
            await IncludeTrainerAsync(colleague);
        }

        foreach (var recipient in recipients.DistinctBy(item => item.EmailAddress, StringComparer.OrdinalIgnoreCase))
        {
            var notice = composer.TrainerReplacement(recipient.Language, recipient.Addressee, title, outcome, integrationEvent.FirstStart);
            await sender.SendAsync(new EmailMessage(recipient.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }

        // The colleague who held a postponed class reads what it changes for them, not what its trainer reads.
        if (outcome == "Postponed" && integrationEvent.CandidateId is Guid holder
            && await trainers.GetByTrainerIdAsync(holder, cancellationToken) is { } former)
        {
            var notice = composer.HeldClassPostponed(former.Language, $"{former.Firstname} {former.Lastname}", title,
                integrationEvent.FirstStart, wasAskedBack: integrationEvent.ProposalId is not null);
            await sender.SendAsync(new EmailMessage(former.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }

        async Task IncludeTrainerAsync(Guid trainerId)
        {
            if (await trainers.GetByTrainerIdAsync(trainerId, cancellationToken) is { } trainer)
            {
                recipients.Add(new ParticipantAccountDto(trainer.EmailAddress, trainer.Firstname, trainer.Lastname, trainer.Language));
            }
        }
    }
}
