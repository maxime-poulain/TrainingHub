using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// The offer anybody reads and the enrollments a member reads, through the CQRS stack's query
/// handlers, against a database (ADR 0128).
/// </summary>
public sealed class OfferedSessionHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// A published session is offered with the seats left, and a seat taken is a seat less.
    /// </summary>
    [Fact]
    public async Task APublishedSession_IsOffered_AndASeatTakenIsASeatLess()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var trainingId = (await _fixture.ReadSessionAsync(trainingSessionId))!.TrainingId.Value;
        (await _fixture.SendAsync(new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" }))
            .ShouldBeSuccess();

        var page = await _fixture.GetOfferedSessionsAsync(trainingId);

        var offered = page.Items.Should().ContainSingle().Which;
        offered.Id.Should().Be(trainingSessionId);
        offered.Mode.Should().Be("Onsite");
        offered.City.Should().Be("Brussels");
        offered.OnsiteSeatsLeft.Should().Be(11);
        offered.RemoteSeatsLeft.Should().BeNull("the session offers no remote seat");
        offered.Price.AmountExcludingVat.Should().Be(450m);
    }

    /// <summary>
    /// A trainer reads their sessions of a training, draft or published; another trainer reads none
    /// (ADR 0122).
    /// </summary>
    [Fact]
    public async Task TheTrainersSessionsOfATraining_AreTheirsAlone()
    {
        var publishedId = await _fixture.APublishedSessionAsync();
        var trainingId = (await _fixture.ReadSessionAsync(publishedId))!.TrainingId.Value;

        var page = await _fixture.GetTrainingSessionsAsync(trainingId);

        page.Items.Should().ContainSingle().Which.Status.Should().Be("Published");
        _fixture.SignInAsAnotherTrainer();
        (await _fixture.GetTrainingSessionsAsync(trainingId)).Items.Should().BeEmpty();
    }

    /// <summary>A draft is offered to nobody, however ready it is.</summary>
    [Fact]
    public async Task ADraft_IsNotOffered()
    {
        var draftId = await _fixture.AReadyDraftAsync();
        var trainingId = (await _fixture.ReadSessionAsync(draftId))!.TrainingId.Value;

        (await _fixture.GetOfferedSessionsAsync(trainingId)).Items.Should().BeEmpty();
    }

    /// <summary>
    /// A member's enrollments read the session they are for, and its training's title as the
    /// Catalog states it.
    /// </summary>
    [Fact]
    public async Task MyEnrollments_ReadTheSessionAndItsTrainingsTitle()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var trainingId = (await _fixture.ReadSessionAsync(trainingSessionId))!.TrainingId.Value;
        _fixture.NameTraining(trainingId, "Event storming, hands on");
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();

        var listed = (await _fixture.GetMemberEnrollmentsAsync()).Items.Single();
        var read = await _fixture.GetEnrollmentAsync(enroll.EnrollmentId);

        foreach (var enrollment in new[] { listed, read! })
        {
            enrollment.Session.Should().BeEquivalentTo(new
            {
                Id = trainingSessionId,
                TrainingId = trainingId,
                TrainingTitle = "Event storming, hands on",
                Status = "Published",
                Mode = "Onsite",
                City = "Brussels"
            });
        }
    }
}
