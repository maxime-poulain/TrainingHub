using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.DomainEvents;

namespace TrainingHub.Shared.Catalog.Application.EventHandlers;

/// <summary>
/// Announces a trainer's creation outside the bounded context: translates the domain event into
/// <see cref="TrainerCreatedIntegrationEvent"/> and stages it in the outbox.
/// </summary>
/// <remarks>
/// This handler is the seam ADR 0002 draws. It replaces the handler that sent the welcome email
/// from inside the transaction — an email that could go out for a save that then failed. Now the
/// handler only records the fact: the outbox row joins the same <c>SaveChanges</c> as the trainer
/// itself, so both commit or neither does, and the welcome email becomes the delivery worker's
/// reaction to the committed fact. The translation to primitives happens here because this is the
/// last place the domain's value objects are in scope and the first place they must not leak.
/// </remarks>
public sealed class PublishIntegrationEventWhenTrainerCreatedDomainEventHandler(
    IIntegrationEventPublisher<IUnitOfWork> publisher,
    IAccountLanguageQuery languages)
    : IDomainEventHandler<TrainerCreatedDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async ValueTask Handle(TrainerCreatedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        // The language the account recorded, as every other notice reads it, rather than the
        // culture of the request that made the trainer: a member who registered in French and
        // happens to browse in English is still written to in French (ADR 0158). Read by the
        // account, because the trainer row is not saved yet when this handler runs.
        var language = await languages
            .ByUserIdAsync(notification.UserId.Value, cancellationToken)
            .ConfigureAwait(false);

        await publisher.PublishAsync(
            new TrainerCreatedIntegrationEvent(
                notification.TrainerId.Value,
                notification.Name.Firstname,
                notification.Name.Lastname,
                notification.ContactEmail.FullAddress,
                language),
            cancellationToken);
    }
}
