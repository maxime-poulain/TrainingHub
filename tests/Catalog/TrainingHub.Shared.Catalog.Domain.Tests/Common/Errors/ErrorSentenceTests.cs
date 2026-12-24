using System.Globalization;
using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using Xunit;

namespace TrainingHub.Shared.Catalog.Domain.Tests.Common.Errors;

/// <summary>
/// Behavior covered for <c>ErrorSentence</c>: the words of a refusal stay apart from its values, so the
/// boundary can say it in another language (ADR 0218).
/// </summary>
public sealed class ErrorSentenceTests
{
    /// <summary>
    /// An interpolated sentence, keeps its values apart.
    /// </summary>
    [Fact]
    public void AnInterpolatedSentence_KeepsItsValuesApart()
    {
        const int maximum = 10;
        const string title = "Domain-Driven Design";

        ErrorSentence sentence = $"No more than {maximum} trainings, and '{title}' is one too many.";

        sentence.Template.Should().Be("No more than {0} trainings, and '{1}' is one too many.");
        sentence.Arguments.Should().Equal(maximum, title);
        sentence.ToString().Should().Be("No more than 10 trainings, and 'Domain-Driven Design' is one too many.");
    }

    /// <summary>
    /// A format, stays in the template.
    /// </summary>
    [Fact]
    public void AFormat_StaysInTheTemplate()
    {
        var time = new TimeOnly(2, 30);
        var day = new DateOnly(2027, 3, 28);

        ErrorSentence sentence = $"{time:HH\\:mm} does not exist on {day:yyyy-MM-dd}.";

        sentence.Template.Should().Be(@"{0:HH\:mm} does not exist on {1:yyyy-MM-dd}.");
        sentence.ToString().Should().Be("02:30 does not exist on 2027-03-28.");
    }

    /// <summary>
    /// A fixed sentence, carries no value and keeps its braces.
    /// </summary>
    [Fact]
    public void AFixedSentence_CarriesNoValueAndKeepsItsBraces()
    {
        ErrorSentence sentence = "Write {name} as it stands.";

        sentence.Arguments.Should().BeEmpty();
        sentence.Template.Should().Be("Write {{name}} as it stands.");
        sentence.ToString().Should().Be("Write {name} as it stands.");
    }

    /// <summary>
    /// The authored sentence, does not follow the culture of the request.
    /// </summary>
    [Fact]
    public void TheAuthoredSentence_DoesNotFollowTheCultureOfTheRequest()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr");

        try
        {
            ErrorSentence sentence = $"The price is {12.5m} euros.";

            sentence.ToString().Should().Be("The price is 12.5 euros.");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// A refusal of the domain, reaches its error with the value that explains it.
    /// </summary>
    [Fact]
    public void ARefusalOfTheDomain_ReachesItsErrorWithTheValueThatExplainsIt()
    {
        var error = WithholdingReason.Create(new string('a', WithholdingReason.MaximumLength + 1))
            .Match(_ => throw new InvalidOperationException("The reason is too long."), errors => errors[0]);

        error.ErrorCode.Should().Be(TrainingErrorCodes.WithholdingReasonTooLong);
        error.Sentence.Arguments.Should().Equal(WithholdingReason.MaximumLength);
        error.ErrorMessage.Should().Be($"A withholding reason cannot exceed {WithholdingReason.MaximumLength} characters.");
    }

    /// <summary>
    /// Two errors that say the same, are equal.
    /// </summary>
    [Fact]
    public void TwoErrorsThatSayTheSame_AreEqual()
    {
        const int maximum = 10;

        new Error(ErrorCodes.Unspecified, $"No more than {maximum}.")
            .Should().Be(new Error(ErrorCodes.Unspecified, "No more than 10."));
    }
}
