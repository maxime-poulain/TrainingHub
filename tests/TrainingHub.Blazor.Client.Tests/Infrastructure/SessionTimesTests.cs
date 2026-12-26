using AwesomeAssertions;
using TrainingHub.Blazor.Client.Infrastructure;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Infrastructure;

/// <summary>The end of a warning or of a suspension, as a member reads it.</summary>
public sealed class SessionTimesTests
{
    /// <summary>An end between two minutes reads as the next one, on the next day if need be, and never earlier.</summary>
    [Theory]
    [InlineData("2027-05-30T10:00:00Z", "Sunday, 30 May 2027", "12:00")]
    [InlineData("2027-05-30T10:00:00.0000001Z", "Sunday, 30 May 2027", "12:01")]
    [InlineData("2027-05-30T10:00:37Z", "Sunday, 30 May 2027", "12:01")]
    [InlineData("2027-05-30T21:59:01Z", "Monday, 31 May 2027", "00:00")]
    public void AnEndBetweenTwoMinutes_ReadsAsTheNextOne(string end, string day, string time)
    {
        var shown = SessionTimes.WholeMinute(FeedbackRightSamples.Utc(end));

        SessionTimes.Day(shown).Should().Be(day);
        SessionTimes.DeadlineTime(shown).Should().Be(time);
    }

    /// <summary>A survey can be answered after a suspension only when it is still open at the minute the member reads.</summary>
    [Theory]
    [InlineData("2027-06-03T10:00:00Z", "2027-05-30T10:00:00Z", "2027-05-30T10:00:00Z")]
    [InlineData("2027-05-30T10:00:01Z", "2027-05-30T10:00:00Z", "2027-05-30T10:00:00Z")]
    [InlineData("2027-05-30T10:00:00Z", "2027-05-30T10:00:00Z", null)]
    [InlineData("2027-05-30T10:00:50Z", "2027-05-30T10:00:37Z", null)]
    [InlineData("2027-04-16T10:00:00Z", "2027-05-30T10:00:00Z", null)]
    public void ASurvey_IsOpenAgainOnlyWhenItOutlastsTheSuspension(string closesAt, string suspendedUntil, string? back)
        => SessionTimes.ReturnBefore(FeedbackRightSamples.Utc(closesAt), FeedbackRightSamples.Utc(suspendedUntil))
            .Should().Be(back is null ? null : FeedbackRightSamples.Utc(back));
}
