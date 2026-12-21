using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Projections;

/// <summary>
/// Which of a session's access details an enrollment reads: the part of its seat, while it is
/// active (ADR 0138, ADR 0166).
/// </summary>
public sealed class SessionAccessTests
{
    private static readonly SessionAccessDto Everything = SessionAccess.Of(Deliveries.Hybrid())!;

    /// <summary>
    /// A seat in the room reads the place, and never the remote room.
    /// </summary>
    [Fact]
    public void AnOnsiteSeat_ReadsThePlaceAlone()
    {
        var access = SessionAccess.For("Confirmed", ["Onsite"], Everything)!;

        access.Street.Should().Be("Rue de la Loi 16");
        access.City.Should().NotBeNull();
        access.RemoteUrl.Should().BeNull("a seat in the room has no use for the remote room");
        access.RemoteInstructions.Should().BeNull();
    }

    /// <summary>
    /// A seat in the remote room reads the remote room, and never the street.
    /// </summary>
    [Fact]
    public void ARemoteSeat_ReadsTheRemoteRoomAlone()
    {
        var access = SessionAccess.For("Confirmed", ["Remote"], Everything)!;

        access.RemoteUrl.Should().Be("https://meet.example.com/room-1");
        access.Street.Should().BeNull("a seat in the remote room has no use for the street");
        access.VenueName.Should().BeNull();
        access.OnsiteInstructions.Should().BeNull();
    }

    /// <summary>
    /// A participant who holds a seat in the room on some days and one in the remote room on others
    /// reads both ways in (ADR 0142).
    /// </summary>
    [Fact]
    public void BothSeatsHeldOverTheDays_ReadThePlaceAndTheRemoteRoom()
    {
        var access = SessionAccess.For("Confirmed", ["Remote", "Onsite"], Everything);

        access.Should().BeEquivalentTo(Everything);
    }

    /// <summary>
    /// An enrollment that no longer takes part reads nothing.
    /// </summary>
    /// <param name="status">An enrollment status other than confirmed.</param>
    [Theory]
    [InlineData("Withdrawn")]
    [InlineData("Canceled")]
    public void AnEnrollmentThatNoLongerTakesPart_ReadsNothing(string status) =>
        SessionAccess.For(status, ["Onsite"], Everything).Should().BeNull();

    /// <summary>
    /// A session with no delivery yet gives no access to anybody.
    /// </summary>
    [Fact]
    public void ASessionWithNoDelivery_GivesNoAccess()
    {
        SessionAccess.Of(null).Should().BeNull();
        SessionAccess.For("Confirmed", ["Onsite"], null).Should().BeNull();
    }

    /// <summary>
    /// The join hands each enrollment the access of its own seat, and nothing of the rest.
    /// </summary>
    [Fact]
    public async Task TheJoin_NarrowsTheSessionToTheEnrollmentsSeat()
    {
        var sessionId = Guid.CreateVersion7();
        var session = new EnrollmentSessionDto
        {
            Id = sessionId,
            TrainingId = Guid.CreateVersion7(),
            Status = "Published",
            Occurrences = []
        };
        var withEveryAccess = EnrollmentSessionProjections.ToEnrollmentSessionDtoExpression.Compile();
        var titles = new Mock<ITrainingTitleQuery>();
        titles
            .Setup(query => query.FindVisibilityAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, TrainingVisibility>());
        var (published, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid());
        var read = withEveryAccess(published) with { Id = sessionId };

        var refunds = Mock.Of<IEnrollmentRefundQuery>();
        var betweenDays = read.Occurrences[0].EndsAt;
        var remote = await Enrollment(sessionId, "Remote").WithSessionAsync(read, titles.Object, refunds, Mock.Of<IExclusionRefundQuery>(), betweenDays);
        var withdrawn = await Enrollment(sessionId, "Onsite", "Withdrawn").WithSessionAsync(read, titles.Object, refunds, Mock.Of<IExclusionRefundQuery>(), betweenDays);

        remote.IsActive.Should().BeTrue();
        withdrawn.IsActive.Should().BeFalse();
        remote.Session!.Access!.RemoteUrl.Should().Be("https://meet.example.com/room-1");
        remote.Session.Access.Street.Should().BeNull();
        withdrawn.Session!.Access.Should().BeNull();
        session.Access.Should().BeNull("a session read on its own carries no access for anybody");
    }

    /// <summary>Withholding hides the title. Deletion or withdrawal removes only the public link.</summary>
    [Theory]
    [InlineData(true, true, null)]
    [InlineData(true, false, "Practical DDD")]
    [InlineData(false, false, "Practical DDD")]
    public async Task HistoryRespectsModerationAndKeepsTheOriginalDates(bool exists, bool withheld, string? expected)
    {
        var (session, _) = Sessions.Published();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate()).ToDto();
        var visibility = new Dictionary<Guid, TrainingVisibility>();
        if (exists)
        {
            visibility.Add(session.TrainingId.Value, new TrainingVisibility(false, withheld));
        }

        var titles = new Mock<ITrainingTitleQuery>(MockBehavior.Strict);
        titles.Setup(query => query.FindVisibilityAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == session.TrainingId.Value), It.IsAny<CancellationToken>()))
            .ReturnsAsync(visibility);

        var read = await enrollment.WithSessionAsync(session.ToEnrollmentSessionDto(), titles.Object,
            Mock.Of<IEnrollmentRefundQuery>(), Mock.Of<IExclusionRefundQuery>(), Moments.Now);

        read.Session!.TrainingTitle.Should().Be(expected);
        read.Session.IsTrainingOnOffer.Should().BeFalse();
        read.Session.Occurrences.Single().StartsAt.Should().Be(session.Occurrences.Single().Schedule.StartsAt);
    }

    private static EnrollmentDto Enrollment(Guid sessionId, string seat, string status = "Confirmed") =>
        new()
        {
            Id = Guid.CreateVersion7(),
            TrainingSessionId = sessionId,
            Seat = seat,
            AgreedPrice = new TrainingSessionPriceDto { AmountExcludingVat = 100m, VatRate = 21, Vat = 21m, AmountIncludingVat = 121m },
            EnrolledAt = DateTimeOffset.UnixEpoch,
            Status = status
        };
}
