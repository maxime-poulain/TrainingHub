using AwesomeAssertions;
using Bunit;
using TrainingHub.Blazor.Client.Components.Sessions;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>
/// A day a session is delivered on, read in Brussels time whatever zone the instant arrives in.
/// </summary>
public sealed class DayTicketTests : ComponentTest
{
    /// <summary>
    /// An instant at 08:00 UTC in March reads as the 15th, from 09:00, in Brussels — and an ear is
    /// given the full date the eye reads from the ticket.
    /// </summary>
    [Fact]
    public void AnInstant_IsReadInBrusselsTime()
    {
        var startsAt = new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero);

        var ticket = Render<DayTicket>(parameters => parameters
            .Add(day => day.StartsAt, startsAt)
            .Add(day => day.EndsAt, startsAt.AddHours(3)));

        ticket.Find(".th-day-number").TextContent.Should().Be("15");
        ticket.Find(".th-day-hours").TextContent.Should().Contain("09:00").And.Contain("12:00");
        ticket.Find(".th-visually-hidden").TextContent.Should().Contain("2027");
    }
}
