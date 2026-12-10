using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainingAggregate.ValueObjects;

namespace TrainingHub.Shared.TrainingCatalog.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Lets a projection written against the aggregate read the topics where the model stores them.
/// </summary>
/// <remarks>
/// The topics are a complex collection mapped on the aggregate's <c>_topics</c> field, because
/// EF Core 11 maps a complex collection only onto an <c>IList&lt;T&gt;</c> and the aggregate exposes
/// a read-only view, which the model therefore ignores (ADR 0107). A projection written in the
/// application layer names <see cref="Training.Topics"/>, as it should — that layer knows the
/// domain, not the mapping — and EF Core cannot translate a property its model ignores.
/// <para>
/// So the adapter adapts the projection rather than the domain adapting its type: every reading of
/// <see cref="Training.Topics"/> becomes a reading of the mapped field, and the rest of the
/// expression is left exactly as written. On SQL Server, the names are then unpacked from the JSON
/// column inside the query.
/// </para>
/// </remarks>
public static class StoredTopics
{
    private static readonly PropertyInfo TopicsProperty =
        typeof(Training).GetProperty(nameof(Training.Topics))
        ?? throw new InvalidOperationException("Training no longer exposes its topics.");

    private static readonly MethodInfo StoredField =
        typeof(EF).GetMethod(nameof(EF.Property))!.MakeGenericMethod(typeof(List<Topic>));

    /// <summary>
    /// Rewrites a projection so that it reads the topics from their column.
    /// </summary>
    /// <typeparam name="TResult">What the projection answers.</typeparam>
    /// <param name="projection">A projection written against the aggregate.</param>
    /// <returns>The same projection, translatable by the model.</returns>
    public static Expression<Func<Training, TResult>> ReadFromTheirColumn<TResult>(
        Expression<Func<Training, TResult>> projection) =>
        (Expression<Func<Training, TResult>>)new TopicsToStoredField().Visit(projection);

    private sealed class TopicsToStoredField : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node) =>
            node.Member == TopicsProperty && node.Expression is not null
                ? Expression.Call(
                    StoredField,
                    Visit(node.Expression),
                    Expression.Constant(TrainingConfiguration.TopicsField))
                : base.VisitMember(node);
    }
}
