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
/// What a member's enrollments ask the Catalog about the trainers who refused them, and which trainer
/// each refusal then names: only one with a public page to write to them through (ADR 0208).
/// </summary>
public sealed class RefusingTrainerPageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid WithAPage = Guid.CreateVersion7();
    private static readonly Guid WithoutAPage = Guid.CreateVersion7();
    private static readonly Guid NeverRefused = Guid.CreateVersion7();

    private readonly Mock<ITrainingTitleQuery> _titles = new();
    private readonly Mock<ITrainingOfferQuery> _offers = new();
    private readonly Mock<ITrainerPublicPageQuery> _pages = new();
    private readonly Mock<IEnrollmentRefundQuery> _refunds = new();
    private readonly Mock<IExclusionRefundQuery> _exclusions = new();
    private readonly List<Guid[]> _asked = [];

    /// <summary>A Catalog where one trainer has a public page and the others have none.</summary>
    public RefusingTrainerPageTests()
    {
        _titles
            .Setup(catalog => catalog.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());
        _offers
            .Setup(catalog => catalog.FindOnOfferAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());
        _pages
            .Setup(catalog => catalog.FindWithPublicPageAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyCollection<Guid>, CancellationToken>((trainers, _) => _asked.Add([.. trainers]))
            .ReturnsAsync(new HashSet<Guid> { WithAPage });
        _refunds
            .Setup(query => query.GetByEnrollmentIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, EnrollmentRefundDto>());
        _exclusions
            .Setup(query => query.GetByEnrollmentIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal?>());
    }

    /// <summary>
    /// A page of enrollments asks once, about each trainer who refused one of them, and names the
    /// trainer on the refusals of the one with a public page alone.
    /// </summary>
    [Fact]
    public async Task APage_AsksOnceAboutTheTrainersWhoRefused_AndNamesOnlyThoseWithAPublicPage()
    {
        var read = await ReadAsync(
            (WithAPage, true), (WithoutAPage, true), (WithAPage, true), (NeverRefused, false));

        read.Items.Select(enrollment => enrollment.RefusedByTrainerId).Should().Equal(WithAPage, null, WithAPage, null);
        _asked.Should().ContainSingle().Which.Should().BeEquivalentTo([WithAPage, WithoutAPage]);
    }

    /// <summary>A page without a refusal asks nothing, so it costs no round trip more than before.</summary>
    [Fact]
    public async Task APageWithoutARefusal_AsksNothing()
    {
        var read = await ReadAsync((WithAPage, false), (NeverRefused, false));

        read.Items.Should().OnlyContain(enrollment => enrollment.RefusedByTrainerId == null);
        _asked.Should().BeEmpty();
    }

    /// <summary>One enrollment read alone names its trainer under the same condition as in the page.</summary>
    [Fact]
    public async Task OneRefusedEnrollment_NamesItsTrainer_OnlyWhenTheyHaveAPublicPage()
    {
        (await ReadOneAsync(WithAPage, refused: true)).RefusedByTrainerId.Should().Be(WithAPage);
        (await ReadOneAsync(WithoutAPage, refused: true)).RefusedByTrainerId.Should().BeNull();
        _asked.Should().HaveCount(2);

        (await ReadOneAsync(WithAPage, refused: false)).RefusedByTrainerId.Should().BeNull();
        _asked.Should().HaveCount(2, "nobody refused the last one");
    }

    private async Task<PagedResult<EnrollmentDto>> ReadAsync(params (Guid Trainer, bool Refused)[] read)
    {
        List<EnrollmentDto> enrollments = [.. read.Select(entry => AnEnrollment(entry.Refused))];
        var sessions = enrollments.Zip(read)
            .ToDictionary(pair => pair.First.TrainingSessionId, pair => ASessionOf(pair.Second.Trainer));

        return await new PagedResult<EnrollmentDto>(enrollments, 1, 20, enrollments.Count).WithSessionsAsync(
            sessions, _titles.Object, _offers.Object, _pages.Object, _refunds.Object, _exclusions.Object, Now);
    }

    private Task<EnrollmentDto> ReadOneAsync(Guid trainer, bool refused) =>
        AnEnrollment(refused).WithSessionAsync(
            ASessionOf(trainer), _titles.Object, _offers.Object, _pages.Object, _refunds.Object, _exclusions.Object, Now);

    private static EnrollmentSessionDto ASessionOf(Guid trainer) => new()
    {
        Id = Guid.CreateVersion7(),
        TrainingId = Guid.CreateVersion7(),
        TrainerId = trainer,
        Status = "Published",
        Occurrences = []
    };

    private static EnrollmentDto AnEnrollment(bool refused) => new()
    {
        Id = Guid.CreateVersion7(),
        TrainingSessionId = Guid.CreateVersion7(),
        Seat = "Onsite",
        AgreedPrice = new TrainingSessionPriceDto { AmountExcludingVat = 100m, VatRate = 21, Vat = 21m, AmountIncludingVat = 121m },
        EnrolledAt = DateTimeOffset.UnixEpoch,
        Status = refused ? "Refused" : "Confirmed",
        RefusedAt = refused ? Now.AddDays(-1) : null
    };
}
