using System.Globalization;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Translations;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Infrastructure;

/// <summary>
/// The words a trainer reads for a cancellation's cause and a reschedule's reason, which the API
/// answers as values rather than words (ADR 0088).
/// </summary>
public sealed class SessionCausesTests : ComponentTest
{
    /// <summary>Every cause the API can answer has its own words, and an unknown one reads as another reason.</summary>
    [Theory]
    [InlineData("TrainerUnavailable", "Trainer unavailable")]
    [InlineData("VenueUnavailable", "Venue unavailable")]
    [InlineData("InsufficientDemand", "Too few participants")]
    [InlineData("Other", "Another reason")]
    [InlineData("TrainingWithdrawn", "Training withdrawn")]
    [InlineData("TrainerWithdrawn", "Trainer withdrawn from their sessions")]
    [InlineData("BelowMinimum", "Minimum number of participants not reached")]
    [InlineData("SomethingNew", "Another reason")]
    [InlineData(null, "Another reason")]
    public void EveryCause_HasItsOwnWords(string? cause, string words) =>
        SessionCauses.Name(cause, Words()).Should().Be(words);

    /// <summary>A reschedule says whether it was planned, and when it was recorded.</summary>
    [Theory]
    [InlineData("Planned", "Planned move, recorded on 2 March 2027")]
    [InlineData("Unforeseen", "Unforeseen move, recorded on 2 March 2027")]
    public void AReschedule_SaysWhetherItWasPlanned(string reason, string words) =>
        SessionCauses.Reschedule(reason, "2 March 2027", Words()).Should().Be(words);

    /// <summary>The causes read in the visitor's language, like every other word of the screen.</summary>
    [Fact]
    public void TheCauses_ReadInTheVisitorsLanguage()
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr");
            SessionCauses.Name("VenueUnavailable", Words()).Should().Be("Lieu indisponible");

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ru");
            SessionCauses.Name("VenueUnavailable", Words()).Should().Be("Место проведения недоступно");
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    private IStringLocalizer<SessionResources> Words() => Services.GetRequiredService<IStringLocalizer<SessionResources>>();
}
