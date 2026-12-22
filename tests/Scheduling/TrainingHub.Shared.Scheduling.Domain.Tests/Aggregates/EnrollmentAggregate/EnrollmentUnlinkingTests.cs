using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>
/// An enrollment is hidden at 24 months (RET-01) and unlinked from its participant 31 days later
/// (RET-04, ADR 0184).
/// </summary>
public sealed class EnrollmentUnlinkingTests
{
    // The title the training carried when the seat was taken.
    private const string Title = "Practical DDD";

    /// <summary>
    /// The owner's example, then the leap day: an end on February 29 or 28 of a leap year reaches its
    /// 24 months on February 28 (RET-01), and its unlinking 31 days later, at the same time of day.
    /// An end just after midnight on February 29 in Brussels is February 28 in UTC, which decides both dates.
    /// </summary>
    [Theory]
    [InlineData("2027-03-01T00:00:00+00:00", "2029-03-01T00:00:00+00:00", "2029-04-01T00:00:00+00:00")]
    [InlineData("2027-03-01T10:00:00+01:00", "2029-03-01T09:00:00+00:00", "2029-04-01T09:00:00+00:00")]
    [InlineData("2028-02-29T10:00:00+00:00", "2030-02-28T10:00:00+00:00", "2030-03-31T10:00:00+00:00")]
    [InlineData("2028-02-28T10:00:00+00:00", "2030-02-28T10:00:00+00:00", "2030-03-31T10:00:00+00:00")]
    [InlineData("2026-02-28T10:00:00+00:00", "2028-02-28T10:00:00+00:00", "2028-03-30T10:00:00+00:00")]
    [InlineData("2028-02-29T00:30:00+01:00", "2030-02-28T23:30:00+00:00", "2030-03-31T23:30:00+00:00")]
    public void UnlinkingDue_Is31DaysAfterTheOperationalWindowInUtc(string endedAt, string hiddenAt, string unlinkedAt)
    {
        var end = Instant(endedAt);
        var hidden = Instant(hiddenAt);
        var due = Instant(unlinkedAt);

        ParticipantRetention.EnrollmentExpired(end, hidden.AddTicks(-1)).Should().BeFalse();
        ParticipantRetention.EnrollmentExpired(end, hidden).Should().BeTrue();
        ParticipantRetention.UnlinkingDue(end, hidden).Should().BeFalse();
        ParticipantRetention.UnlinkingDue(end, due.AddTicks(-1)).Should().BeFalse();
        ParticipantRetention.UnlinkingDue(end, due).Should().BeTrue();
    }

    /// <summary>
    /// A tick before the window closes, as it closes and a tick before the 31 days are over, the
    /// participant and every detail stay. RET-01 already hides the enrollment from the second instant.
    /// </summary>
    [Theory]
    [InlineData(0, -1)]
    [InlineData(0, 0)]
    [InlineData(31, -1)]
    public async Task UnlinkExpiredParticipant_BeforeTheGraceEnds_ChangesNothing(int days, long ticks)
    {
        var (session, enrollment, end) = await AnExcludedEnrollmentAsync();
        var participant = enrollment.Participant;
        var motive = enrollment.ExclusionMotive;
        var now = end.AddMonths(ParticipantRetention.EnrollmentMonths).AddDays(days).AddTicks(ticks);

        enrollment.UnlinkExpiredParticipant(end, now).ShouldBeSuccess();

        enrollment.Participant.Should().Be(participant);
        enrollment.ExclusionMotive.Should().Be(motive);
        enrollment.Reprimands.Should().ContainSingle();
        enrollment.CorrectedExclusions.Should().ContainSingle();
        session.Id.Should().Be(enrollment.TrainingSessionId);
    }

    /// <summary>
    /// 31 days after the 24 months the participant becomes the enrollment's own key and every discipline
    /// detail goes, with the declaration about the prerequisites (ENR-93), while the seat, its changes, the agreed price, the agreed title (ENR-49) and the
    /// exclusion instant stay.
    /// </summary>
    [Fact]
    public async Task UnlinkExpiredParticipant_WhenTheGraceEnds_UnlinksAndKeepsWhatTotalsRead()
    {
        var (_, enrollment, end) = await AnExcludedEnrollmentAsync();
        var participant = enrollment.Participant;
        var changes = enrollment.SeatChanges.ToList();
        var excludedAt = enrollment.ExcludedAt;
        var now = end.AddMonths(ParticipantRetention.EnrollmentMonths).AddDays(ParticipantRetention.UnlinkingGraceDays);

        enrollment.PrerequisitesDeclaration.Should().NotBeNull();
        enrollment.UnlinkExpiredParticipant(end, now).ShouldBeSuccess();

        enrollment.Participant.Should().NotBe(participant);
        enrollment.PrerequisitesDeclaration.Should().BeNull("nobody is left whose statement it was");
        enrollment.Participant.Value.Should().Be(enrollment.Id.Value);
        enrollment.ExclusionMotive.Should().BeNull();
        enrollment.ExcludedBy.Should().BeNull();
        enrollment.Reprimands.Should().BeEmpty();
        enrollment.CorrectedExclusions.Should().BeEmpty();
        enrollment.Status.Should().Be(EnrollmentStatus.Excluded);
        enrollment.ExcludedAt.Should().Be(excludedAt);
        enrollment.Seat.Should().Be(DeliveryChoice.Onsite);
        enrollment.SeatChanges.Should().Equal(changes);
        enrollment.AgreedPrice.Should().Be(Prices.Standard);
        enrollment.AgreedTitle.Should().Be(AgreedTitle.Create(Title).ShouldBeSuccess());
        enrollment.DomainEvents.Should().BeEmpty();
    }

    // An enrollment that changed seat, drew a reprimand, was excluded, reinstated and excluded again,
    // with the instant it ended.
    private static async Task<(TrainingSession Session, Enrollment Enrollment, DateTimeOffset End)> AnExcludedEnrollmentAsync()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(),
            null, DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now,
            agreedTitle: AgreedTitle.Create(Title).ShouldBeSuccess(),
            prerequisites: Prerequisites.Of("Basic SQL"),
            confirmedPrerequisites: Prerequisites.Of("Basic SQL").Reference))
            .ShouldBeSuccess();
        var first = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        EnrollmentDomainService.ChangeSeat(session, enrollment, first.Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        var now = session.Occurrences.Min(day => day.Schedule.EndsAt).AddHours(1);
        var administrator = UserId.Generate();
        var theft = ExclusionMotive.Create("Theft", "Explained at the meeting").ShouldBeSuccess();
        EnrollmentDomainService.RecordReprimand(session, enrollment, administrator, session.TrainerId, false,
            ReprimandSeverity.Minor, now, Justifications.Of("Recorded incident")).ShouldBeSuccess();
        EnrollmentDomainService.Exclude(session, enrollment, administrator, null, true, theft, now).ShouldBeSuccess();
        EnrollmentDomainService.Reinstate(session, enrollment, administrator, true, now.AddMinutes(1), Justifications.Of("Wrong participant"))
            .ShouldBeSuccess();
        EnrollmentDomainService.Exclude(session, enrollment, administrator, null, true, theft, now.AddMinutes(2)).ShouldBeSuccess();
        enrollment.ClearDomainEvents();
        session.ClearDomainEvents();
        return (session, enrollment, enrollment.ExcludedAt!.Value);
    }

    private static DateTimeOffset Instant(string text)
        => DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
