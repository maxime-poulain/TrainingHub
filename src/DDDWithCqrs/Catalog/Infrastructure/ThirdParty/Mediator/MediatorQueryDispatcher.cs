using TrainingHub.Shared.Application.CQS;
using Mediator;

namespace TrainingHub.DDDWithCqrs.Catalog.Infrastructure.ThirdParty.Mediator;

/// <summary>
/// Implements <see cref="IQueryDispatcher"/> using MediatR.
/// </summary>
public sealed class MediatorQueryDispatcher(IMediator mediator) : IQueryDispatcher
{
    /// <summary>
    /// Sends a query to its handler through the mediator.
    /// </summary>
    public ValueTask<TResult> DispatchAsync<TResult>(Shared.Application.CQS.IQuery<TResult> query, CancellationToken cancellationToken = default)
    {
        return mediator.Send(query, cancellationToken);
    }
}
