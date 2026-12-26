using AwesomeAssertions;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.Specifications;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Catalog.Domain.Tests.Specifications;

/// <summary>
/// The administrative withholding rule, asked in memory and through its criteria.
/// </summary>
public sealed class TrainingIsWithheldSpecificationTests
{
    /// <summary>
    /// Both evaluations distinguish withholding from voluntary withdrawal and publication.
    /// </summary>
    [Fact]
    public async Task BothEvaluations_OnlyWithheldTrainingsSatisfyTheRule()
    {
        var published = await new TrainingBuilder().BuildValidAsync();
        var withdrawn = await new TrainingBuilder().BuildWithdrawnAsync();
        var withheld = await new TrainingBuilder().BuildValidAsync();
        withheld.Withhold(WithholdingReason.Create("Misleading claims.").ShouldBeSuccess()).ShouldBeSuccess();

        var specification = TrainingIsWithheldSpecification.Instance;
        specification.IsSatisfiedBy(published).Should().BeFalse();
        specification.IsSatisfiedBy(withdrawn).Should().BeFalse();
        specification.IsSatisfiedBy(withheld).Should().BeTrue();

        new[] { published, withdrawn, withheld }.AsQueryable()
            .Where(specification.Criteria).ToList().Should().ContainSingle().Which.Should().BeSameAs(withheld);
    }

    /// <summary>
    /// An existing specification follows the current state when the sanction is lifted.
    /// </summary>
    [Fact]
    public async Task BothEvaluations_AReleasedTrainingNoLongerSatisfiesTheRule()
    {
        var training = await new TrainingBuilder().BuildWithdrawnAsync();
        training.Withhold(WithholdingReason.Create("Misleading claims.").ShouldBeSuccess()).ShouldBeSuccess();

        var specification = TrainingIsWithheldSpecification.Instance;
        specification.IsSatisfiedBy(training).Should().BeTrue();

        training.Release().ShouldBeSuccess();

        specification.IsSatisfiedBy(training).Should().BeFalse();
        new[] { training }.AsQueryable().Where(specification.Criteria).ToList().Should().BeEmpty();
    }
}
