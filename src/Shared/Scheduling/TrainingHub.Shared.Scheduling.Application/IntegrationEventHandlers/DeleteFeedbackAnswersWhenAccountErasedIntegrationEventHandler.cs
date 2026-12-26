using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Deletes every answer an erased account gave to a feedback survey, its stars and comments included.
/// </summary>
/// <remarks>
/// A consumer of its own, beside <see cref="WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler"/>, so
/// that a conflict on an enrollment delays no deletion and the other way around. Delivered twice, it finds
/// nothing the second time. An answer changed meanwhile raises the conflict, and the outbox delivers the fact
/// again (ADR 0220).
/// </remarks>
public sealed class DeleteFeedbackAnswersWhenAccountErasedIntegrationEventHandler(
    IFeedbackAnswerRepository answerRepository, ISchedulingUnitOfWork unitOfWork)
    : IIntegrationEventHandler<AccountErasedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "DeleteFeedbackAnswersOfErasedAccount";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(AccountErasedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        foreach (var answer in await answerRepository.GetByAuthorAsync(UserId.Create(integrationEvent.UserId), cancellationToken))
        {
            answerRepository.Delete(answer);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
