using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Deletes every answer an erased account gave to a feedback survey, its stars and comments included, and those
/// the administration removed, with the warnings and the suspension they led to (ADR 0225).
/// </summary>
/// <remarks>
/// A consumer of its own, beside <see cref="WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler"/>, so
/// that a conflict on an enrollment delays no deletion and the other way around. Delivered twice, it finds
/// nothing the second time. An answer changed meanwhile raises the conflict, and the outbox delivers the fact
/// again (ADR 0220).
/// </remarks>
public sealed class DeleteFeedbackAnswersWhenAccountErasedIntegrationEventHandler(
    IFeedbackAnswerRepository answerRepository,
    IRemovedAnswerRepository removedAnswerRepository,
    IFeedbackRightRepository feedbackRightRepository,
    ISchedulingUnitOfWork unitOfWork)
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

        var account = UserId.Create(integrationEvent.UserId);
        foreach (var answer in await answerRepository.GetByAuthorAsync(account, cancellationToken))
        {
            answerRepository.Delete(answer);
        }

        foreach (var removed in await removedAnswerRepository.GetByMemberAsync(account, cancellationToken))
        {
            removedAnswerRepository.Delete(removed);
        }

        if (await feedbackRightRepository.GetByMemberAsync(account, cancellationToken) is { } right)
        {
            feedbackRightRepository.Delete(right);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
