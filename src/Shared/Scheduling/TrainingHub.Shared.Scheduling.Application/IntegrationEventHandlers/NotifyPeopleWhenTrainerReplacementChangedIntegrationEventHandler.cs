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
        if (outcome is "Accepted" or "Postponed")
        {
            if (outcome == "Postponed")
            {
                var participants = await accounts.GetByTrainingSessionIdAsync(integrationEvent.TrainingSessionId, cancellationToken);
                recipients.AddRange(participants.Where(member => member.CanceledEnrollmentId is null));
            }

            await IncludeTrainerAsync(integrationEvent.OwnerId);
        }

        if (outcome != "Pending" && integrationEvent.RequestedBy is Guid requester
            && await accounts.GetByParticipantIdAsync(requester, cancellationToken) is { } member)
        {
            recipients.Add(member);
        }

        if (outcome is "Pending" or "Accepted" && integrationEvent.CandidateId is Guid colleague)
        {
            await IncludeTrainerAsync(colleague);
        }

        foreach (var recipient in recipients.DistinctBy(item => item.EmailAddress, StringComparer.OrdinalIgnoreCase))
        {
            var notice = composer.TrainerReplacement(recipient.Language, recipient.Addressee, title, outcome, integrationEvent.FirstStart);
            await sender.SendAsync(new EmailMessage(recipient.EmailAddress, notice.Subject, notice.Body), cancellationToken);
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
