using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Open;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RequestParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RetractParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ReturnFromParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.DecideParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// A break asked for, answered and ended early through the command handlers, judged on what the query
/// handlers read back (ADR 0199).
/// </summary>
public sealed class ParticipationBreakHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the database.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// ENR-67, ENR-68. A request reads back pending, the trainer reads it on the roster and approves it, and both reads
    /// then agree on the classes missed, the seat kept and the way in withheld.
    /// </summary>
    [Fact]
    public async Task AnApprovedBreak_ReadsTheSameForTheParticipantAndTheTrainer()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var (session, enrollment) = await _fixture.EnrolledWeeklyAsync();
        var days = (await ReadAsync(enrollment)).Session!.Occurrences;
        days.Select(day => day.CanTakeBreak).Should().Equal(false, true, true, true, false);

        (await RequestAsync(enrollment, days, 3, 1, 2)).ShouldBeSuccess();

        var asked = await ReadAsync(enrollment);
        asked.Should().BeEquivalentTo(new { Status = "Confirmed", IsActive = true, CanRequestBreak = false, CanReturnFromBreak = false });
        asked.ParticipationBreak!.BreakStatus.Should().Be("Requested");
        asked.Session!.Occurrences.Should().OnlyContain(day => !day.OnBreak, "nothing changes before the approval");
        var pending = await RosterAsync(session);
        pending.CanDecideBreak.Should().BeTrue();
        pending.OnBreakOccurrences.Should().BeEmpty();

        (await DecideAsync(session, enrollment, pending.ParticipationBreak!.RequestedAt, true)).ShouldBeSuccess();

        foreach (var read in new[] { await ReadAsync(enrollment), await ListedAsync() })
        {
            read.Should().BeEquivalentTo(new { Status = "Confirmed", IsActive = true, CanRequestBreak = false, CanReturnFromBreak = true });
            read.ParticipationBreak.Should().BeEquivalentTo(
                new { BreakStatus = "Approved", ResumesAt = days[3].StartsAt, DecidedAt = (DateTimeOffset?)_fixture.Now });
            read.Session!.Occurrences.Select(day => day.OnBreak).Should().Equal(false, true, true, false, false);
            read.Session.Occurrences.Should().OnlyContain(day => day.Seat == "Onsite" && !day.CanTakeBreak);
        }

        (await ReadAsync(enrollment)).Participation.Should().BeEquivalentTo(new { OnBreak = 2, Pending = 3, Absent = 0, Unknown = 0 });
        var roster = await RosterAsync(session);
        roster.CanDecideBreak.Should().BeFalse();
        roster.OnBreakOccurrences.Should().BeEquivalentTo([days[1].Id, days[2].Id]);
        (await _fixture.ReadSessionAsync(session))!.Occurrences.Should().OnlyContain(day => day.Occupancy.Total == 1);
    }

    /// <summary>
    /// ENR-72, ATT-33. The sheet of a missed class names the participant without a mark, and returning gives back only
    /// what has not begun.
    /// </summary>
    [Fact]
    public async Task ReturningEarly_KeepsWhatWasMissed_AndRestoresTheRest()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var (session, enrollment) = await _fixture.EnrolledWeeklyAsync();
        var days = (await ReadAsync(enrollment)).Session!.Occurrences;
        (await RequestAsync(enrollment, days, 3, 1, 2)).ShouldBeSuccess();
        (await DecideAsync(session, enrollment, _fixture.Now, true)).ShouldBeSuccess();
        _fixture.Now = days[1].StartsAt;
        (await OpenSheetAsync(session, days[1].Id)).ShouldBeSuccess();
        var sheet = await SheetAsync(session, days[1].Id);
        sheet.Entries.Should().BeEmpty();
        sheet.OnBreak.Should().Equal(new ParticipantOnBreakDto(enrollment, "Ada", "Lovelace"));

        (await ReturnAsync(enrollment)).ShouldBeSuccess();
        (await ReturnAsync(enrollment, new InvalidOperationException())).ShouldBeSuccess();

        var back = await ReadAsync(enrollment);
        back.ParticipationBreak.Should().BeEquivalentTo(
            new { BreakStatus = "Ended", EndedAt = (DateTimeOffset?)_fixture.Now, ResumesAt = days[2].StartsAt });
        back.CanReturnFromBreak.Should().BeFalse();
        back.Session!.Occurrences.Select(day => day.OnBreak).Should().Equal(false, true, false, false, false);
        back.Participation!.OnBreak.Should().Be(1);
        _fixture.Now = days[4].EndsAt;
        (await ReadAsync(enrollment)).Participation.Should().BeEquivalentTo(new { OnBreak = 1, Absent = 0, Unknown = 4 });
    }

    /// <summary>Every refusal, stale read, foreign caller and lost race leaves the enrollment as it was.</summary>
    [Fact]
    public async Task ARefusal_NeverReachesTheSave()
    {
        var saves = new InvalidOperationException("A refusal must not save.");
        var (session, enrollment) = await _fixture.EnrolledWeeklyAsync();
        var days = (await ReadAsync(enrollment)).Session!.Occurrences;

        (await RequestAsync(enrollment, days, 2, saves, 0, 1)).ShouldContainError(EnrollmentErrorCodes.InvalidBreak);
        (await RequestAsync(enrollment, [.. days.Select(day => day with { StartsAt = day.StartsAt.AddHours(1) })], 2, saves, 1))
            .ShouldContainError(EnrollmentErrorCodes.BreakChanged);
        (await RetractAsync(enrollment, saves)).ShouldContainError(EnrollmentErrorCodes.BreakChanged);
        (await ReturnAsync(enrollment, saves)).ShouldContainError(EnrollmentErrorCodes.BreakChanged);
        (await RequestAsync(enrollment, days, 2, new ConcurrencyConflictException("Changed.", saves), 1))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadEnrollmentAsync(enrollment))!.ParticipationBreaks.Should().BeEmpty();

        (await RequestAsync(enrollment, days, 2, 1)).ShouldBeSuccess();
        (await DecideAsync(session, enrollment, _fixture.Now.AddTicks(1), true, saves)).ShouldContainError(EnrollmentErrorCodes.BreakChanged);
        (await DecideAsync(session, Guid.NewGuid(), _fixture.Now, true, saves)).ShouldContainError(ErrorCodes.NotFound);
        _fixture.SignInAsAnotherTrainer();
        (await DecideAsync(session, enrollment, _fixture.Now, true, saves)).ShouldContainError(ErrorCodes.NotFound);
        var member = _fixture.Member;
        _fixture.SignInAsAnotherMember();
        (await RetractAsync(enrollment, saves)).ShouldContainError(ErrorCodes.NotFound);
        (await ReturnAsync(enrollment, saves)).ShouldContainError(ErrorCodes.NotFound);
        (await RequestAsync(enrollment, days, 2, saves, 1)).ShouldContainError(ErrorCodes.NotFound);

        var stored = (await _fixture.ReadEnrollmentAsync(enrollment))!;
        stored.Participant.Should().Be(member);
        stored.ParticipationBreaks.Should().ContainSingle().Which.IsPending.Should().BeTrue();
    }

    /// <summary>A request taken back leaves the roster, twice without a second save, and another may follow.</summary>
    [Fact]
    public async Task ARetractedRequest_LeavesTheRoster()
    {
        var (session, enrollment) = await _fixture.EnrolledWeeklyAsync();
        var days = (await ReadAsync(enrollment)).Session!.Occurrences;
        (await RequestAsync(enrollment, days, 2, 1)).ShouldBeSuccess();

        (await RetractAsync(enrollment)).ShouldBeSuccess();
        (await RetractAsync(enrollment, new InvalidOperationException())).ShouldBeSuccess();

        (await RosterAsync(session)).Should().BeEquivalentTo(new { ParticipationBreak = (ParticipationBreakDto?)null, CanDecideBreak = false });
        (await ReadAsync(enrollment)).Should().BeEquivalentTo(
            new { CanRequestBreak = true, ParticipationBreak = new { BreakStatus = "Retracted" } });
    }

    private Task<Result> RequestAsync(Guid enrollment, IReadOnlyList<EnrollmentOccurrenceDto> days, int back, params int[] missed)
        => RequestAsync(enrollment, days, back, null, missed);

    private Task<Result> RequestAsync(
        Guid enrollment, IReadOnlyList<EnrollmentOccurrenceDto> days, int back, Exception? saveFails, params int[] missed)
        => _fixture.SendAsync(new RequestParticipationBreakCommand(enrollment, new ParticipationBreakRequest(
            [.. missed.Select(day => new BreakOccurrenceRequest(days[day].Id, days[day].StartsAt))],
            new BreakOccurrenceRequest(days[back].Id, days[back].StartsAt))), saveFails);

    private Task<Result> RetractAsync(Guid enrollment, Exception? saveFails = null)
        => _fixture.SendAsync(new RetractParticipationBreakCommand(enrollment), saveFails);

    private Task<Result> ReturnAsync(Guid enrollment, Exception? saveFails = null)
        => _fixture.SendAsync(new ReturnFromParticipationBreakCommand(enrollment), saveFails);

    private Task<Result> DecideAsync(Guid session, Guid enrollment, DateTimeOffset requestedAt, bool approved, Exception? saveFails = null)
        => _fixture.SendAsync(new DecideParticipationBreakCommand(session, enrollment, requestedAt, approved), saveFails);

    private Task<Result> OpenSheetAsync(Guid session, Guid day)
        => _fixture.SendAsync(new OpenAttendanceSheetCommand { TrainingSessionId = session, TrainingOccurrenceId = day });

    private async Task<AttendanceSheetDto> SheetAsync(Guid session, Guid day) => (await _fixture.GetAttendanceSheetAsync(session, day))!;

    private async Task<EnrollmentDto> ReadAsync(Guid enrollment) => (await _fixture.GetEnrollmentAsync(enrollment))!;

    private async Task<EnrollmentDto> ListedAsync() => (await _fixture.GetMemberEnrollmentsAsync()).Items.Single();

    private async Task<SessionParticipantDto> RosterAsync(Guid session) => (await _fixture.GetParticipantsAsync(session))!.Items.Single();
}
