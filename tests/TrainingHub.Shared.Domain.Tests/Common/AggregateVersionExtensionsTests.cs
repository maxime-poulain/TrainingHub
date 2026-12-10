using AwesomeAssertions;
using TrainingHub.Shared.Domain.Common;
using Xunit;

namespace TrainingHub.Shared.Domain.Tests.Common;

/// <summary>
/// Behavior covered for <c>AggregateVersionExtensions</c>.
/// </summary>
public sealed class AggregateVersionExtensionsTests
{
    /// <summary>
    /// Is at version, matching version, returns true.
    /// </summary>
    [Fact]
    public void IsAtVersion_MatchingVersion_ReturnsTrue()
    {
        var aggregate = new AggregateRootTests.TestAggregate();

        aggregate.IsAtVersion(aggregate.RowVersion).Should().BeTrue();
    }

    /// <summary>
    /// Is at version, different version, returns false.
    /// </summary>
    [Fact]
    public void IsAtVersion_DifferentVersion_ReturnsFalse()
    {
        var aggregate = new AggregateRootTests.TestAggregate();

        aggregate.IsAtVersion([1, 2, 3, 4, 5, 6, 7, 8]).Should().BeFalse();
    }

    /// <summary>
    /// Is at version, compares content rather than reference.
    /// </summary>
    [Fact]
    public void IsAtVersion_ComparesContentRatherThanReference()
    {
        var aggregate = new AggregateRootTests.TestAggregate();

        // A version read back from an ETag is a fresh array; only its bytes matter.
        aggregate.IsAtVersion([.. aggregate.RowVersion]).Should().BeTrue();
    }

    /// <summary>
    /// Is at version, null version, throws argument null exception.
    /// </summary>
    [Fact]
    public void IsAtVersion_NullVersion_ThrowsArgumentNullException()
    {
        var aggregate = new AggregateRootTests.TestAggregate();

        var act = () => aggregate.IsAtVersion(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
