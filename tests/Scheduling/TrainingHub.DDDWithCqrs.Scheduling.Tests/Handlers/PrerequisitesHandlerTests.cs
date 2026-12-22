using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetPrerequisites;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RequestParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ReturnFromParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.DecideParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.InviteAfterClose;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// ENR-90 to ENR-93 through the command and query handlers: what a member reads before taking a
/// seat, what they declare, and what is kept of it (ADR 0203).
/// </summary>
public sealed class PrerequisitesHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <inheritdoc />
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <inheritdoc />
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>AC-ENR-70. Nothing is saved until the text read is the text declared.</summary>
    [Fact]
    public async Task Enroll_RequiresTheDeclaration_AndKeepsIt()
    {
        var session = await StatingAsync("Basic SQL");

        (await _fixture.SendAsync(Enroll(session, null))).ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        (await _fixture.SendAsync(Enroll(session, "not a reference")))
            .ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        (await _fixture.ReadSessionAsync(session))!.Occupancy.Total.Should().Be(0);

        var stated = (await _fixture.GetPrerequisitesAsync(session))!;
        stated.Text.Should().Be("Basic SQL");
        var enroll = Enroll(session, stated.Reference);
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();

        var enrollment = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        enrollment.ConfirmedPrerequisites.Should().Be("Basic SQL");
        enrollment.PrerequisitesConfirmedAt.Should().Be(_fixture.Now);
        (await _fixture.GetMemberEnrollmentsAsync()).Items.Should().ContainSingle()
            .Which.ConfirmedPrerequisites.Should().Be("Basic SQL");
    }

    /// <summary>
    /// AC-ENR-72 and AC-ENR-73. A text that changed after it was read is refused, and one that
    /// changes after the declaration rewrites nothing.
    /// </summary>
    [Fact]
    public async Task AChangedText_IsReadAgainBeforeTheSeat_AndRewritesNothingAfterIt()
    {
        var session = await StatingAsync("Basic SQL");
        var before = (await _fixture.GetPrerequisitesAsync(session))!;
        await RestateAsync(session, "Advanced SQL");

        (await _fixture.SendAsync(Enroll(session, before.Reference)))
            .ShouldContainError(EnrollmentErrorCodes.PrerequisitesChanged);
        (await _fixture.ReadSessionAsync(session))!.Occupancy.Total.Should().Be(0);

        var enroll = Enroll(session, (await _fixture.GetPrerequisitesAsync(session))!.Reference);
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        await RestateAsync(session, "Expert SQL");

        (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.ConfirmedPrerequisites.Should().Be("Advanced SQL");
    }

    /// <summary>AC-ENR-70. A training that states none asks nothing and keeps nothing.</summary>
    [Fact]
    public async Task WithoutPrerequisites_NothingIsAsked()
    {
        var session = await _fixture.APublishedSessionAsync();

        (await _fixture.GetPrerequisitesAsync(session)).Should().Be(new SessionPrerequisitesDto());
        var enroll = Enroll(session, null);
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();

        var enrollment = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        enrollment.ConfirmedPrerequisites.Should().BeNull();
        enrollment.PrerequisitesConfirmedAt.Should().BeNull();
    }

    /// <summary>A session nobody can enroll in states nothing to read, and an empty identifier names none.</summary>
    [Fact]
    public async Task ASessionThatIsNotPublished_IsNotFound()
    {
        (await _fixture.GetPrerequisitesAsync(Guid.NewGuid())).Should().BeNull();

        var validator = new GetPrerequisitesByTrainingSessionIdQueryValidator();
        validator.Validate(new GetPrerequisitesByTrainingSessionIdQuery()).IsValid.Should().BeFalse();
        validator.Validate(new GetPrerequisitesByTrainingSessionIdQuery { TrainingSessionId = Guid.NewGuid() })
            .IsValid.Should().BeTrue();
    }

    /// <summary>
    /// ENR-90. A session kept for its participants takes nobody new, so the text of a training that
    /// left the offer is not read through it.
    /// </summary>
    [Fact]
    public async Task ASessionKeptForItsParticipants_IsNotFound()
    {
        var session = await StatingAsync("Basic SQL");
        var stated = (await _fixture.GetPrerequisitesAsync(session))!;
        (await _fixture.SendAsync(Enroll(session, stated.Reference))).ShouldBeSuccess();

        await _fixture.KeepForItsParticipantsAsync(session);

        (await _fixture.GetPrerequisitesAsync(session)).Should().BeNull();
    }

    /// <summary>AC-ENR-71. A late invitation takes the same step when the member accepts it.</summary>
    [Fact]
    public async Task ALateInvitation_TakesTheSameStep()
    {
        var session = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        await RestateAsync(session, "Basic SQL");
        var stated = (await _fixture.GetPrerequisitesAsync(session))!;
        for (var index = 0; index < 4; index++)
        {
            (await _fixture.SendAsync(Enroll(session, stated.Reference))).ShouldBeSuccess();
            _fixture.SignInAsAnotherMember();
        }

        _fixture.Now = (await _fixture.ReadSessionAsync(session))!.EnrollmentPeriod!.ClosesAt;
        (await _fixture.SendAsync(new InviteAfterCloseCommand
        {
            TrainingSessionId = session,
            MemberId = _fixture.Member.Value,
            Remote = true
        })).ShouldBeSuccess();
        var invited = (await _fixture.ReadSessionAsync(session))!;
        var offer = invited.LateApprovals.Single();
        EnrollInTrainingSessionCommand Accept(string? reference) => new()
        {
            TrainingSessionId = session,
            Seat = "Onsite",
            WaitingEntryId = offer.OfferId.Value,
            ReviewedOffer = LateOfferRevision.For(invited, offer).Reference,
            PrerequisitesReference = reference
        };

        (await _fixture.SendAsync(Accept(null))).ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        (await _fixture.ReadSessionAsync(session))!.LateApprovals.Single().AcceptedAt.Should().BeNull();

        var accept = Accept(stated.Reference);
        (await _fixture.SendAsync(accept)).ShouldBeSuccess();
        (await _fixture.GetEnrollmentAsync(accept.EnrollmentId))!.ConfirmedPrerequisites.Should().Be("Basic SQL");
    }

    /// <summary>AC-ENR-71. A transfer asks again, and the seat it replaces is kept until then.</summary>
    [Fact]
    public async Task ATransfer_TakesTheSameStep()
    {
        var (source, destination) = await _fixture.TransferSessionsAsync();
        var original = Enroll(source, null);
        (await _fixture.SendAsync(original)).ShouldBeSuccess();
        await RestateAsync(destination, "Basic SQL");

        (await _fixture.SendAsync(await TransferAsync(original.EnrollmentId, destination, null))).ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        (await _fixture.GetEnrollmentAsync(original.EnrollmentId))!.Status.Should().Be("Confirmed");

        var transfer = await TransferAsync(original.EnrollmentId, destination, (await _fixture.GetPrerequisitesAsync(destination))!.Reference);
        (await _fixture.SendAsync(transfer)).ShouldBeSuccess();
        (await _fixture.GetEnrollmentAsync(transfer.EnrollmentId))!.ConfirmedPrerequisites.Should().Be("Basic SQL");
        (await _fixture.GetEnrollmentAsync(original.EnrollmentId))!.ConfirmedPrerequisites.Should().BeNull();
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
        var enroll = Enroll(session, (await _fixture.GetPrerequisitesAsync(session))!.Reference);
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        await RestateAsync(session, "Advanced SQL");

        await TakeABreakAndReturnAsync(session, enroll.EnrollmentId);

        (await _fixture.ReadEnrollmentAsync(enroll.EnrollmentId))!.PrerequisitesDeclaration!.Text.Should().Be("Basic SQL");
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
        var enroll = Enroll(source, null);
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var original = enroll.EnrollmentId;
        await TakeABreakAsync(source, original);
        await RestateAsync(destination, "Basic SQL");
        var before = (await _fixture.GetPrerequisitesAsync(destination))!;
        await RestateAsync(destination, "Advanced SQL");
        async Task ShouldStandAsync(string status, string breakStatus, int sourceSeats, int destinationSeats, params bool[] onBreak)
        {
            var read = (await _fixture.GetEnrollmentAsync(original))!;
            read.Status.Should().Be(status);
            read.ParticipationBreak!.BreakStatus.Should().Be(breakStatus);
            var stored = (await _fixture.ReadEnrollmentAsync(original))!;
            var held = (await _fixture.ReadSessionAsync(source))!;
            held.Occurrences.OrderBy(day => day.Schedule.StartsAt)
                .Select(day => stored.IsOnBreakFor(day.Id)).Should().Equal(onBreak);
            held.Occupancy.Total.Should().Be(sourceSeats);
            held.Occurrences.Should().OnlyContain(day => day.Occupancy.Total == sourceSeats);
            (await _fixture.ReadSessionAsync(destination))!.Occupancy.Total.Should().Be(destinationSeats);
        }

        (await _fixture.SendAsync(await TransferAsync(original, destination, null)))
            .ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        await ShouldStandAsync("Confirmed", "Approved", 1, 0, false, true, false, false, false);
        (await _fixture.SendAsync(await TransferAsync(original, destination, before.Reference)))
            .ShouldContainError(EnrollmentErrorCodes.PrerequisitesChanged);
        await ShouldStandAsync("Confirmed", "Approved", 1, 0, false, true, false, false, false);

        var transfer = await TransferAsync(original, destination, (await _fixture.GetPrerequisitesAsync(destination))!.Reference);
        (await _fixture.SendAsync(transfer)).ShouldBeSuccess();

        await ShouldStandAsync("Withdrawn", "Ended", 0, 1, false, false, false, false, false);
        var taken = (await _fixture.GetEnrollmentAsync(transfer.EnrollmentId))!;
        taken.ConfirmedPrerequisites.Should().Be("Advanced SQL");
        taken.ParticipationBreak.Should().BeNull();
    }

    private async Task<EnrollInTrainingSessionCommand> TransferAsync(Guid original, Guid destination, string? reference)
    {
        var training = (await _fixture.ReadSessionAsync(destination))!.TrainingId.Value;
        var offers = await _fixture.GetOfferedSessionsAsync(training);
        return new EnrollInTrainingSessionCommand
        {
            TrainingSessionId = destination,
            Seat = "Remote",
            TransferFromEnrollmentId = original,
            ReviewedOffer = offers.Items.Single(item => item.Id == destination).OfferRevision,
            PrerequisitesReference = reference
        };
    }

    private async Task TakeABreakAndReturnAsync(Guid session, Guid enrollment)
    {
        await TakeABreakAsync(session, enrollment);
        (await _fixture.SendAsync(new ReturnFromParticipationBreakCommand(enrollment))).ShouldBeSuccess();
        (await _fixture.GetEnrollmentAsync(enrollment))!.ParticipationBreak!.BreakStatus.Should().Be("Ended");
    }

    private async Task TakeABreakAsync(Guid session, Guid enrollment)
    {
        var days = (await _fixture.GetEnrollmentAsync(enrollment))!.Session!.Occurrences;
        (await _fixture.SendAsync(new RequestParticipationBreakCommand(enrollment, new ParticipationBreakRequest(
            [new BreakOccurrenceRequest(days[1].Id, days[1].StartsAt)],
            new BreakOccurrenceRequest(days[2].Id, days[2].StartsAt))))).ShouldBeSuccess();
        (await _fixture.SendAsync(new DecideParticipationBreakCommand(session, enrollment, _fixture.Now, true))).ShouldBeSuccess();
    }

    private async Task<Guid> StatingAsync(string prerequisites)
    {
        var session = await _fixture.APublishedSessionAsync();
        await RestateAsync(session, prerequisites);
        return session;
    }

    private async Task RestateAsync(Guid session, string prerequisites)
        => _fixture.StatePrerequisites((await _fixture.ReadSessionAsync(session))!.TrainingId.Value, prerequisites);

    private static EnrollInTrainingSessionCommand Enroll(Guid session, string? reference)
        => new() { TrainingSessionId = session, Seat = "Onsite", PrerequisitesReference = reference };
}
