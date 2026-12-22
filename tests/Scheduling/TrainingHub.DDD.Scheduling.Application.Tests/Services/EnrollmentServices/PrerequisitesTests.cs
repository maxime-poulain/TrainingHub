using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.EnrollmentServices;

/// <summary>
/// ENR-90 to ENR-93 through <see cref="EnrollmentApplicationService"/>: what a member reads before
/// taking a seat, what they declare, and what is kept of it (ADR 0203).
/// </summary>
public sealed class PrerequisitesTests : IAsyncLifetime
{
    private TrainingSessionServiceTestFixture _fixture = null!;

    /// <inheritdoc />
    public async Task InitializeAsync() => _fixture = await TrainingSessionServiceTestFixture.CreateAsync();

    /// <inheritdoc />
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>AC-ENR-70. Nothing is saved until the text read is the text declared.</summary>
    [Fact]
    public async Task Enroll_RequiresTheDeclaration_AndKeepsIt()
    {
        var session = await StatingAsync("Basic SQL");

        (await EnrollAsync(session, null)).ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        (await EnrollAsync(session, "not a reference")).ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        (await _fixture.ReadSessionAsync(session))!.Occupancy.Total.Should().Be(0);

        var stated = await ReadAsync(session);
        stated.Text.Should().Be("Basic SQL");
        var enrollment = await ReadEnrollmentAsync((await EnrollAsync(session, stated.Reference)).ShouldBeSuccess());

        enrollment.ConfirmedPrerequisites.Should().Be("Basic SQL");
        enrollment.PrerequisitesConfirmedAt.Should().Be(_fixture.Now);
    }

    /// <summary>
    /// AC-ENR-72 and AC-ENR-73. A text that changed after it was read is refused, and one that
    /// changes after the declaration rewrites nothing.
    /// </summary>
    [Fact]
    public async Task AChangedText_IsReadAgainBeforeTheSeat_AndRewritesNothingAfterIt()
    {
        var session = await StatingAsync("Basic SQL");
        var before = await ReadAsync(session);
        await RestateAsync(session, "Advanced SQL");

        (await EnrollAsync(session, before.Reference)).ShouldContainError(EnrollmentErrorCodes.PrerequisitesChanged);
        (await _fixture.ReadSessionAsync(session))!.Occupancy.Total.Should().Be(0);

        var enrollmentId = (await EnrollAsync(session, (await ReadAsync(session)).Reference)).ShouldBeSuccess();
        await RestateAsync(session, "Expert SQL");

        (await ReadEnrollmentAsync(enrollmentId)).ConfirmedPrerequisites.Should().Be("Advanced SQL");
    }

    /// <summary>AC-ENR-70. A training that states none asks nothing and keeps nothing.</summary>
    [Fact]
    public async Task WithoutPrerequisites_NothingIsAsked()
    {
        var session = (await _fixture.APublishedSessionAsync()).Id;

        (await ReadAsync(session)).Should().Be(new SessionPrerequisitesDto());
        var enrollment = await ReadEnrollmentAsync((await EnrollAsync(session, null)).ShouldBeSuccess());

        enrollment.ConfirmedPrerequisites.Should().BeNull();
        enrollment.PrerequisitesConfirmedAt.Should().BeNull();
    }

    /// <summary>A session nobody can enroll in states nothing to read.</summary>
    [Fact]
    public async Task ASessionThatIsNotPublished_IsNotFound()
        => (await _fixture.RunAsMemberAsync(service => service.GetPrerequisitesAsync(Guid.NewGuid())))
            .ShouldContainError(ErrorCodes.NotFound);

    /// <summary>
    /// ENR-90. A session kept for its participants takes nobody new, so the text of a training that
    /// left the offer is not read through it.
    /// </summary>
    [Fact]
    public async Task ASessionKeptForItsParticipants_IsNotFound()
    {
        var session = await StatingAsync("Basic SQL");
        (await EnrollAsync(session, (await ReadAsync(session)).Reference)).ShouldBeSuccess();

        await _fixture.KeepForItsParticipantsAsync(session);

        (await _fixture.RunAsMemberAsync(service => service.GetPrerequisitesAsync(session)))
            .ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>AC-ENR-71. A late invitation takes the same step when the member accepts it.</summary>
    [Fact]
    public async Task ALateInvitation_TakesTheSameStep()
    {
        var session = await StatingAsync("Basic SQL");
        var stated = await ReadAsync(session);
        for (var index = 0; index < 4; index++)
        {
            (await EnrollAsync(session, stated.Reference)).ShouldBeSuccess();
            _fixture.SignInAsAnotherMember();
        }

        _fixture.Now = (await _fixture.ReadSessionAsync(session))!.EnrollmentPeriod!.ClosesAt;
        (await _fixture.RunAsync(service => service.InviteAfterCloseAsync(
            session, new LateInvitationRequest(_fixture.Member.Value, true)))).ShouldBeSuccess();
        var invited = (await _fixture.ReadSessionAsync(session))!;
        var offer = invited.LateApprovals.Single();
        Task<Result<Guid>> AcceptAsync(string? reference) => _fixture.RunAsMemberAsync(service =>
            service.EnrollFromOfferAsync(session, offer.OfferId.Value,
                offerRevision: LateOfferRevision.For(invited, offer).Reference, prerequisitesReference: reference));

        (await AcceptAsync(null)).ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        (await _fixture.ReadSessionAsync(session))!.LateApprovals.Single().AcceptedAt.Should().BeNull();

        var enrollment = await ReadEnrollmentAsync((await AcceptAsync(stated.Reference)).ShouldBeSuccess());
        enrollment.ConfirmedPrerequisites.Should().Be("Basic SQL");
    }

    /// <summary>AC-ENR-71. A transfer asks again, and the seat it replaces is kept until then.</summary>
    [Fact]
    public async Task ATransfer_TakesTheSameStep()
    {
        var (source, destination) = await _fixture.TransferSessionsAsync();
        var original = await ReadEnrollmentAsync((await EnrollAsync(source, null)).ShouldBeSuccess());
        await RestateAsync(destination, "Basic SQL");

        (await TransferAsync(original, destination, null)).ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        (await ReadEnrollmentAsync(original.Id)).Status.Should().Be("Confirmed");

        var replacement = (await TransferAsync(original, destination, (await ReadAsync(destination)).Reference)).ShouldBeSuccess();
        (await ReadEnrollmentAsync(replacement)).ConfirmedPrerequisites.Should().Be("Basic SQL");
        (await ReadEnrollmentAsync(original.Id)).ConfirmedPrerequisites.Should().BeNull();
    }

    /// <summary>
    /// ENR-91, ENR-93. A break keeps the seat, so asking for one, approving it and returning early ask
    /// for no declaration, even when the text changed since. What was declared, or never was, stays.
    /// </summary>
    [Fact]
    public async Task ABreakAndTheReturnFromIt_AskForNothing()
    {
        var (session, undeclared) = await _fixture.EnrolledWeeklyAsync();
        await TakeABreakAndReturnAsync(session, undeclared);
        _fixture.SignInAsAnotherMember();
        await RestateAsync(session, "Basic SQL");
        var declared = (await EnrollAsync(session, (await ReadAsync(session)).Reference)).ShouldBeSuccess();
        await RestateAsync(session, "Advanced SQL");

        await TakeABreakAndReturnAsync(session, declared);

        (await _fixture.ReadEnrollmentAsync(declared))!.PrerequisitesDeclaration!.Text.Should().Be("Basic SQL");
        (await _fixture.ReadEnrollmentAsync(undeclared))!.PrerequisitesDeclaration.Should().BeNull();
    }

    /// <summary>
    /// ENR-73, ENR-91. A transfer takes a new seat, so it asks for the declaration during a break too. Until it
    /// is made, the break and the seats stay as they were. The transfer then closes the break.
    /// </summary>
    [Fact]
    public async Task ATransferDuringABreak_AsksFirst_ThenClosesTheBreak()
    {
        var (source, destination) = await _fixture.WeeklyTransferSessionsAsync();
        var original = await ReadEnrollmentAsync((await EnrollAsync(source, null)).ShouldBeSuccess());
        await TakeABreakAsync(source, original.Id);
        await RestateAsync(destination, "Basic SQL");
        var before = await ReadAsync(destination);
        await RestateAsync(destination, "Advanced SQL");
        async Task ShouldStandAsync(string status, string breakStatus, int sourceSeats, int destinationSeats, params bool[] onBreak)
        {
            var read = await ReadEnrollmentAsync(original.Id);
            read.Status.Should().Be(status);
            read.ParticipationBreak!.BreakStatus.Should().Be(breakStatus);
            var stored = (await _fixture.ReadEnrollmentAsync(original.Id))!;
            var held = (await _fixture.ReadSessionAsync(source))!;
            held.Occurrences.OrderBy(day => day.Schedule.StartsAt)
                .Select(day => stored.IsOnBreakFor(day.Id)).Should().Equal(onBreak);
            held.Occupancy.Total.Should().Be(sourceSeats);
            held.Occurrences.Should().OnlyContain(day => day.Occupancy.Total == sourceSeats);
            (await _fixture.ReadSessionAsync(destination))!.Occupancy.Total.Should().Be(destinationSeats);
        }

        (await TransferAsync(original, destination, null)).ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        await ShouldStandAsync("Confirmed", "Approved", 1, 0, false, true, false, false, false);
        (await TransferAsync(original, destination, before.Reference)).ShouldContainError(EnrollmentErrorCodes.PrerequisitesChanged);
        await ShouldStandAsync("Confirmed", "Approved", 1, 0, false, true, false, false, false);

        var replacement = (await TransferAsync(original, destination, (await ReadAsync(destination)).Reference)).ShouldBeSuccess();

        await ShouldStandAsync("Withdrawn", "Ended", 0, 1, false, false, false, false, false);
        var taken = await ReadEnrollmentAsync(replacement);
        taken.ConfirmedPrerequisites.Should().Be("Advanced SQL");
        taken.ParticipationBreak.Should().BeNull();
    }

    private async Task<Result<Guid>> TransferAsync(EnrollmentDto original, Guid destination, string? reference)
    {
        var offers = await _fixture.RunAsVisitorAsync(service =>
            service.GetByTrainingAsync(original.Session!.TrainingId, new PageRequest()));
        return await _fixture.RunAsMemberAsync(service => service.EnrollAsync(new EnrollmentRequest
        {
            TrainingSessionId = destination,
            Seat = "Remote",
            TransferFromEnrollmentId = original.Id,
            ReviewedOffer = offers.Items.Single(item => item.Id == destination).OfferRevision,
            PrerequisitesReference = reference
        }));
    }

    private async Task TakeABreakAndReturnAsync(Guid session, Guid enrollment)
    {
        await TakeABreakAsync(session, enrollment);
        (await _fixture.RunAsMemberAsync(service => service.ReturnFromBreakAsync(enrollment))).ShouldBeSuccess();
        (await ReadEnrollmentAsync(enrollment)).ParticipationBreak!.BreakStatus.Should().Be("Ended");
    }

    private async Task TakeABreakAsync(Guid session, Guid enrollment)
    {
        var days = (await ReadEnrollmentAsync(enrollment)).Session!.Occurrences;
        (await _fixture.RunAsMemberAsync(service => service.RequestBreakAsync(enrollment, new ParticipationBreakRequest(
            [new BreakOccurrenceRequest(days[1].Id, days[1].StartsAt)],
            new BreakOccurrenceRequest(days[2].Id, days[2].StartsAt))))).ShouldBeSuccess();
        (await _fixture.RunAsync(service => service.DecideBreakAsync(session, enrollment, _fixture.Now, true))).ShouldBeSuccess();
    }

    private async Task<Guid> StatingAsync(string prerequisites)
    {
        var session = (await _fixture.APublishedSessionAsync()).Id;
        await RestateAsync(session, prerequisites);
        return session;
    }

    private async Task RestateAsync(Guid session, string prerequisites)
        => _fixture.StatePrerequisites((await _fixture.ReadSessionAsync(session))!.TrainingId.Value, prerequisites);

    private async Task<SessionPrerequisitesDto> ReadAsync(Guid session)
        => (await _fixture.RunAsMemberAsync(service => service.GetPrerequisitesAsync(session))).ShouldBeSuccess();

    private async Task<EnrollmentDto> ReadEnrollmentAsync(Guid enrollment)
        => (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollment))).ShouldBeSuccess();

    private Task<Result<Guid>> EnrollAsync(Guid session, string? reference)
        => _fixture.RunAsMemberAsync(service => service.EnrollAsync(
            new EnrollmentRequest { TrainingSessionId = session, Seat = "Onsite", PrerequisitesReference = reference }));
}
