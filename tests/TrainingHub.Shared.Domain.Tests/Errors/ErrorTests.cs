using AwesomeAssertions;
using TrainingHub.Shared.Domain.Errors;
using TrainingHub.Shared.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Domain.Tests.Errors;

/// <summary>
/// Behavior covered for <c>Error</c>.
/// </summary>
public sealed class ErrorTests
{
    /// <summary>
    /// Constructor, sets properties.
    /// </summary>
    [Fact]
    public void Constructor_SetsProperties()
    {
        var error = new Error(SampleErrorCodes.One, "test error");

        error.ErrorCode.Should().Be(SampleErrorCodes.One);
        error.ErrorMessage.Should().Be("test error");
    }

    /// <summary>
    /// Equals, same code and message, returns true.
    /// </summary>
    [Fact]
    public void Equals_SameCodeAndMessage_ReturnsTrue()
    {
        var error1 = new Error(SampleErrorCodes.One, "test error");
        var error2 = new Error(SampleErrorCodes.One, "test error");

        error1.Equals(error2).Should().BeTrue();
    }

    /// <summary>
    /// Equals, different code, returns false.
    /// </summary>
    [Fact]
    public void Equals_DifferentCode_ReturnsFalse()
    {
        var error1 = new Error(SampleErrorCodes.One, "test error");
        var error2 = new Error(SampleErrorCodes.Other, "test error");

        error1.Equals(error2).Should().BeFalse();
    }

    /// <summary>
    /// Equals, different message, returns false.
    /// </summary>
    [Fact]
    public void Equals_DifferentMessage_ReturnsFalse()
    {
        var error1 = new Error(SampleErrorCodes.One, "error 1");
        var error2 = new Error(SampleErrorCodes.One, "error 2");

        error1.Equals(error2).Should().BeFalse();
    }

    /// <summary>
    /// To string, returns formatted string.
    /// </summary>
    [Fact]
    public void ToString_ReturnsFormattedString()
    {
        var error = new Error(SampleErrorCodes.One, "test error");

        error.ToString().Should().Be("Sample.One: test error");
    }

    /// <summary>
    /// Get hash code, same code and message, returns same hash.
    /// </summary>
    [Fact]
    public void GetHashCode_SameCodeAndMessage_ReturnsSameHash()
    {
        var error1 = new Error(SampleErrorCodes.One, "test error");
        var error2 = new Error(SampleErrorCodes.One, "test error");

        error1.GetHashCode().Should().Be(error2.GetHashCode());
    }
}
