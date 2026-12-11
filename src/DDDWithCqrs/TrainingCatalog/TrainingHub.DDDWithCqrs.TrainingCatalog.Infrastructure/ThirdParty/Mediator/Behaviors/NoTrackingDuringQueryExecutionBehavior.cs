using Mediator;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.TrainingCatalog.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.TrainingCatalog.Infrastructure.ThirdParty.Mediator.Behaviors;

/// <summary>
/// Disables EF Core tracking during query execution.
/// </summary>
public sealed class NoTrackingDuringQueryExecutionBehavior<TRequest, TResponse>(
    TrainingContext trainingContext) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull, IMessage
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    public async ValueTask<TResponse> Handle(
        TRequest request,
        MessageHandlerDelegate<TRequest, TResponse> next,
        CancellationToken cancellationToken)
    {
        if (request is not IQuery)
        {
            return await next(request, cancellationToken);
        }

        var originalTrackingBehavior = trainingContext.ChangeTracker.QueryTrackingBehavior;
        try
        {
            trainingContext.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
            return await next(request, cancellationToken);
        }
        finally
        {
            trainingContext.ChangeTracker.QueryTrackingBehavior = originalTrackingBehavior;
        }
    }
}
