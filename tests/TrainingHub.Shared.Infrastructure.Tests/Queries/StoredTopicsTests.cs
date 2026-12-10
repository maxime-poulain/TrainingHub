using System.Linq.Expressions;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.TrainingCatalog.Application.Projections;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.TrainingCatalog.Infrastructure.ThirdParty.EfCore.Configurations;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Queries;

/// <summary>
/// The rewrite that lets the shared training projection read the topics from their column.
/// </summary>
/// <remarks>
/// Whether SQL Server translates the result is the CQRS integration suite's to prove, and it does,
/// through the read by identifier. What is checked here is the rewrite itself: the one member it
/// exists to replace is gone, and nothing else in the projection moved (ADR 0107).
/// </remarks>
public sealed class StoredTopicsTests
{
    /// <summary>
    /// The rewritten projection, reads the field and never the ignored property.
    /// </summary>
    [Fact]
    public void TheRewrittenProjection_ReadsTheFieldAndNeverTheIgnoredProperty()
    {
        var rewritten = StoredTopics.ReadFromTheirColumn(TrainingProjections.ToDtoExpression);

        var reads = new ReadCollector();
        reads.Visit(rewritten);

        reads.Members.Should().NotContain(
            nameof(Training.Topics),
            "the model ignores the property, and a query naming it cannot be translated");
        reads.StoredFields.Should().Equal(
            ["_topics"],
            "the topics are mapped on the aggregate's field, and read through it exactly once");
    }

    /// <summary>
    /// The rewritten projection, leaves every other field as the shared one maps it.
    /// </summary>
    [Fact]
    public void TheRewrittenProjection_LeavesEveryOtherFieldAsTheSharedOneMapsIt()
    {
        var rewritten = StoredTopics.ReadFromTheirColumn(TrainingProjections.ToDtoExpression);

        rewritten.Body.ToString().Should().Be(
            TrainingProjections.ToDtoExpression.Body.ToString()
                .Replace("training.Topics", "Property(training, \"_topics\")", StringComparison.Ordinal),
            "the rewrite replaces one member, and a projection that drifted anywhere else would be "
            + "a second mapping of the same DTO, which is what TrainingProjections exists to prevent");
    }

    private sealed class ReadCollector : ExpressionVisitor
    {
        public List<string> Members { get; } = [];

        public List<string> StoredFields { get; } = [];

        protected override Expression VisitMember(MemberExpression node)
        {
            Members.Add(node.Member.Name);
            return base.VisitMember(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.DeclaringType == typeof(EF) && node.Arguments[1] is ConstantExpression field)
            {
                StoredFields.Add((string)field.Value!);
            }

            return base.VisitMethodCall(node);
        }
    }
}
