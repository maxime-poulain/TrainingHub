using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Projections;

/// <summary>
/// What a page of a member's enrollments asks the Catalog about its trainings, and what each
/// enrollment then reads of its own: the present title, whether anybody can open the training in
/// the catalog, and whether the administration withholds it (ADR 0185, ADR 0187).
/// </summary>
public sealed class EnrollmentTrainingStandingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// A page whose trainings are all on offer asks which are, and nothing about withholding: a
    /// training on offer cannot be withheld.
    /// </summary>
    [Fact]
    public async Task APageWhoseTrainingsAreAllOnOffer_AsksNothingAboutWithholding()
    {
        var offered = Guid.CreateVersion7();
        var (page, sessions) = PageOver(offered);
        var offers = Offers(onOffer: [offered], withheld: []);

        var read = await page.WithSessionsAsync(
            sessions, Titles((offered, "Practical DDD")), offers.Object, NoPageAsked(), NoRefund(), NoProratedRefund(), Now);

        var session = read.Items.Should().ContainSingle().Which.Session!;
        session.TrainingIsOnOffer.Should().BeTrue();
        session.TrainingIsWithheld.Should().BeFalse();
        offers.Verify(
            catalog => catalog.FindWithheldAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    /// Of a page that names a training on offer, one its trainer withdrew, one the administration
    /// withholds and one the Catalog no longer holds, the two it still holds off the offer are asked
    /// about, once, and the withheld one alone is said to be.
    /// </summary>
    [Fact]
    public async Task OnlyTheTrainingsOffTheOffer_AreAskedAbout_AndTheWithheldOneAloneIsSaidToBe()
    {
        var offered = Guid.CreateVersion7();
        var withdrawn = Guid.CreateVersion7();
        var withheld = Guid.CreateVersion7();
        var deleted = Guid.CreateVersion7();
        var (page, sessions) = PageOver(offered, withdrawn, withheld, deleted);
        var offers = Offers(onOffer: [offered], withheld: [withheld]);

        var read = await page.WithSessionsAsync(
            sessions,
            Titles((offered, "Practical DDD"), (withdrawn, "Event Storming"), (withheld, "Miracle DDD")),
            offers.Object, NoPageAsked(), NoRefund(), NoProratedRefund(), Now);

        var standing = read.Items.ToDictionary(
            enrollment => enrollment.Session!.TrainingId,
            enrollment => (enrollment.Session!.TrainingTitle, enrollment.Session.TrainingIsOnOffer, enrollment.Session.TrainingIsWithheld));
        standing[offered].Should().Be(("Practical DDD", true, false));
        standing[withdrawn].Should().Be(("Event Storming", false, false));
        standing[withheld].Should().Be(("Miracle DDD", false, true));
        standing[deleted].Should().Be((null, false, false));
        offers.Verify(
            catalog => catalog.FindWithheldAsync(
                It.Is<IReadOnlyCollection<Guid>>(asked => asked.Count == 2 && asked.Contains(withdrawn) && asked.Contains(withheld)),
                It.IsAny<CancellationToken>()),
            Times.Once);
        offers.Verify(
            catalog => catalog.FindWithheldAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // One confirmed enrollment per training, each in a published session of its own.
    private static (PagedResult<EnrollmentDto> Page, Dictionary<Guid, EnrollmentSessionDto> Sessions) PageOver(
        params Guid[] trainings)
    {
        var sessions = trainings.ToDictionary(
            _ => Guid.CreateVersion7(),
            training => new EnrollmentSessionDto { Id = Guid.CreateVersion7(), TrainingId = training, Status = "Published", Occurrences = [] });
        List<EnrollmentDto> enrollments =
        [
            .. sessions.Keys.Select(session => new EnrollmentDto
            {
                Id = Guid.CreateVersion7(),
                TrainingSessionId = session,
                Seat = "Onsite",
                AgreedPrice = new TrainingSessionPriceDto { AmountExcludingVat = 100m, VatRate = 21, Vat = 21m, AmountIncludingVat = 121m },
                EnrolledAt = DateTimeOffset.UnixEpoch,
                Status = "Confirmed"
            })
        ];

        return (new PagedResult<EnrollmentDto>(enrollments, 1, 20, enrollments.Count), sessions);
    }

    private static ITrainingTitleQuery Titles(params (Guid Training, string Title)[] held)
    {
        var titles = new Mock<ITrainingTitleQuery>();
        titles
            .Setup(catalog => catalog.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(held.ToDictionary(training => training.Training, training => training.Title));

        return titles.Object;
    }

    private static Mock<ITrainingOfferQuery> Offers(HashSet<Guid> onOffer, HashSet<Guid> withheld)
    {
        var offers = new Mock<ITrainingOfferQuery>();
        offers
            .Setup(catalog => catalog.FindOnOfferAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(onOffer);
        offers
            .Setup(catalog => catalog.FindWithheldAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(withheld);

        return offers;
    }

    // Fails the read that asks it anything: nobody was refused.
    private static ITrainerPublicPageQuery NoPageAsked() => new Mock<ITrainerPublicPageQuery>(MockBehavior.Strict).Object;

    private static IEnrollmentRefundQuery NoRefund()
    {
        var refunds = new Mock<IEnrollmentRefundQuery>();
        refunds
            .Setup(query => query.GetByEnrollmentIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, EnrollmentRefundDto>());

        return refunds.Object;
    }

    private static IExclusionRefundQuery NoProratedRefund()
    {
        var exclusions = new Mock<IExclusionRefundQuery>();
        exclusions
            .Setup(query => query.GetByEnrollmentIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal?>());

        return exclusions.Object;
    }
}
