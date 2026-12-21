using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// Behavior covered for <see cref="AgreedTitle"/>: the title an enrollment keeps of its training,
/// as the Catalog stated it when the seat was taken (ADR 0185).
/// </summary>
public sealed class AgreedTitleTests
{
    /// <summary>
    /// A title is kept as stated, without the spaces around it, from one character to the longest
    /// title the Catalog allows.
    /// </summary>
    /// <param name="length">How long the title is.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(AgreedTitle.MaximumLength)]
    public void Create_ATitleWithinTheBound_IsKeptWithoutTheSpacesAroundIt(int length)
    {
        var stated = new string('a', length);

        var title = AgreedTitle.Create($"  {stated} ").ShouldBeSuccess();

        title.Value.Should().Be(stated);
        title.ToString().Should().Be(stated);
    }

    /// <summary>
    /// A title with nothing in it, or longer than a title may be, is refused: there is nothing an
    /// enrollment could keep.
    /// </summary>
    /// <param name="stated">The title as stated.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t ")]
    public void Create_ATitleWithNothingInIt_IsRefused(string? stated)
        => AgreedTitle.Create(stated!).ShouldContainError(EnrollmentErrorCodes.InvalidAgreedTitle);

    /// <summary>
    /// One character past the bound is refused, while the spaces around a title that fits do not
    /// count against it.
    /// </summary>
    [Fact]
    public void Create_ATitleOneCharacterTooLong_IsRefused()
    {
        var longest = new string('a', AgreedTitle.MaximumLength);

        AgreedTitle.Create(longest + "a").ShouldContainError(EnrollmentErrorCodes.InvalidAgreedTitle);
        AgreedTitle.Create($" {longest} ").ShouldBeSuccess();
    }

    /// <summary>
    /// Two titles that differ only in their capitals are the same title, as they are to the
    /// Catalog; any other difference makes two titles.
    /// </summary>
    [Fact]
    public void TwoTitles_AreTheSame_WhenOnlyTheirCapitalsDiffer()
    {
        var kept = AgreedTitle.Create("Practical DDD").ShouldBeSuccess();

        kept.Should().Be(AgreedTitle.Create("PRACTICAL ddd").ShouldBeSuccess());
        kept.GetHashCode().Should().Be(AgreedTitle.Create("practical DDD").ShouldBeSuccess().GetHashCode());
        kept.Should().NotBe(AgreedTitle.Create("Advanced DDD").ShouldBeSuccess());
        kept.Value.Should().Be("Practical DDD");
    }
}
