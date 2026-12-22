using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// Behavior covered for <see cref="StatedPrerequisites"/>, its <see cref="PrerequisitesReference"/>
/// and the <see cref="PrerequisitesDeclaration"/> a confirmation makes (ENR-90 to ENR-92).
/// </summary>
public sealed class StatedPrerequisitesTests
{
    /// <summary>A text within the bound is kept as stated, its surrounding spaces aside.</summary>
    [Fact]
    public void Create_WithinTheBound_TrimsAndKeepsTheText()
    {
        var longest = new string('a', StatedPrerequisites.MaximumLength);

        Prerequisites.Of(" Basic SQL.\nA laptop. ").Text.Should().Be("Basic SQL.\nA laptop.");
        Prerequisites.Of($" {longest} ").Text.Should().Be(longest);
    }

    /// <summary>A blank text, or one beyond the bound, is nothing to confirm or to declare.</summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Create_Blank_IsRefused(string? text)
    {
        StatedPrerequisites.Create(text!).ShouldContainError(EnrollmentErrorCodes.InvalidPrerequisites);
        PrerequisitesDeclaration.Create(text!, Moments.Now).ShouldContainError(EnrollmentErrorCodes.InvalidPrerequisites);
        StatedPrerequisites.Create(new string('a', StatedPrerequisites.MaximumLength + 1))
            .ShouldContainError(EnrollmentErrorCodes.InvalidPrerequisites);
    }

    /// <summary>The reference names one exact text and survives the trip to the member and back.</summary>
    [Fact]
    public void Reference_NamesOneExactText()
    {
        var stated = Prerequisites.Of("Basic SQL");

        PrerequisitesReference.TryFrom(stated.Reference.Value, out var sentBack).Should().BeTrue();
        sentBack.Should().Be(stated.Reference).And.Be(Prerequisites.Of(" Basic SQL ").Reference);
        sentBack.Should().NotBe(Prerequisites.Of("basic SQL").Reference);
    }

    /// <summary>What is no reference confirms nothing.</summary>
    /// <param name="value">What was sent back.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Basic SQL")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public void TryFrom_WhatIsNoReference_ConfirmsNothing(string? value)
    {
        PrerequisitesReference.TryFrom(value, out var reference).Should().BeFalse();
        reference.Should().BeNull();
    }

    /// <summary>Confirming the text stated declares that text, at that instant in UTC.</summary>
    [Fact]
    public void Confirm_TheTextStated_DeclaresItAtThatInstant()
    {
        var stated = Prerequisites.Of("Basic SQL");
        var inBrussels = Moments.Now.ToOffset(TimeSpan.FromHours(2));

        var declaration = stated.Confirm(stated.Reference, inBrussels).ShouldBeSuccess();

        declaration.Text.Should().Be("Basic SQL");
        declaration.DeclaredAt.Should().Be(Moments.Now);
        declaration.DeclaredAt.Offset.Should().Be(TimeSpan.Zero);
        declaration.Should().Be(PrerequisitesDeclaration.Create("Basic SQL", Moments.Now).ShouldBeSuccess());
        declaration.Should().NotBe(PrerequisitesDeclaration.Create("Basic SQL", Moments.Now.AddTicks(1)).ShouldBeSuccess());
    }

    /// <summary>Confirming nothing, and confirming another text, are two different refusals.</summary>
    [Fact]
    public void Confirm_NothingOrAnotherText_IsRefused()
    {
        var stated = Prerequisites.Of("Advanced SQL");

        stated.Confirm(null, Moments.Now).ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        stated.Confirm(Prerequisites.Of("Basic SQL").Reference, Moments.Now)
            .ShouldContainError(EnrollmentErrorCodes.PrerequisitesChanged);
    }
}
