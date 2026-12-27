using System.Text.Json;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ExcludeEnrollment;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RecordReprimand;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RefuseEnrollment;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ReinstateEnrollment;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordTime;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Close;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Open;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordMark;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.DeclineOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Leave;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Reconfirm;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Withdraw;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RescheduleOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// Enrolling and withdrawing through their command handlers, and reading what they wrote through
/// the query handlers, each judged on what a second session reads back (ADR 0127).
/// </summary>
public sealed class EnrollmentHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>AC-ENR-57. The old commitment may overlap. The new one appears exactly once.</summary>
    [Fact]
    public async Task Transfer_OnlyReplacesTheCallersConfirmedEnrollment()
    {
        var (source, destination) = await _fixture.TransferSessionsAsync();
        var original = new EnrollInTrainingSessionCommand { TrainingSessionId = source, Seat = "Onsite" };
        (await _fixture.SendAsync(original)).ShouldBeSuccess();
        var enrollment = (await _fixture.GetEnrollmentAsync(original.EnrollmentId))!;
        var offers = await _fixture.GetOfferedSessionsAsync(enrollment.Session!.TrainingId);
        var transfer = new EnrollInTrainingSessionCommand
        {
            TrainingSessionId = destination,
            Seat = "Remote",
            TransferFromEnrollmentId = original.EnrollmentId,
            ReviewedOffer = offers.Items.Single(item => item.Id == destination).OfferRevision
        };
        (await _fixture.SendAsync(transfer)).ShouldBeSuccess();
        (await _fixture.SendAsync(transfer)).ShouldContainError(EnrollmentErrorCodes.NotActive);

        var page = await _fixture.GetMemberEnrollmentsAsync();
        page.Items.Should().HaveCount(2);
        var before = page.Items.Single(item => item.Id == original.EnrollmentId);
        var after = page.Items.Single(item => item.Id == transfer.EnrollmentId);
        before.CanTransfer.Should().BeFalse();
        before.Session!.Access.Should().BeNull();
        before.OutgoingTransferId.Should().NotBeNull().And.Be(after.IncomingTransferId);
        after.Status.Should().Be("Confirmed");
        after.Session!.Access.Should().NotBeNull();

        _fixture.SignInAsAnotherMember();
        (await _fixture.SendAsync(new EnrollInTrainingSessionCommand
        {
            TrainingSessionId = source,
            Seat = "Onsite",
            TransferFromEnrollmentId = after.Id
        })).ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadSessionAsync(destination))!.Occupancy.Total.Should().Be(1);
    }

    /// <summary>Check the following appointment before accepting an earlier class.</summary>
    [Fact]
    public async Task Enroll_ShortTrip_StoresOnlyAfterAcceptance()
    {
        var (morning, afternoon) = await _fixture.ShortTripAsync();
        (await _fixture.SendAsync(new EnrollInTrainingSessionCommand { TrainingSessionId = afternoon, Seat = "Onsite" }))
            .ShouldBeSuccess();
        var request = new EnrollInTrainingSessionCommand { TrainingSessionId = morning, Seat = "Onsite" };
        var warning = (await _fixture.SendAsync(request)).ShouldBeFailure().Single();

        warning.ErrorCode.Should().Be(TrainingSessionErrorCodes.TravelWarning);
        (await _fixture.GetEnrollmentAsync(request.EnrollmentId)).Should().BeNull();
        (await _fixture.SendAsync(new EnrollInTrainingSessionCommand
        {
            TrainingSessionId = morning,
            Seat = "Onsite",
            TravelAcknowledgment = warning.Acknowledgment
        })).ShouldBeSuccess();
        (await _fixture.GetMemberEnrollmentsAsync()).Items.Should().HaveCount(2);
    }

    /// <summary>Both reads agree on the affected dates, effective time and loss of access.</summary>
    [Fact]
    public async Task Leave_ShowsRemainingClassesThenEndsParticipationOnce()
    {
        var session = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = session, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var command = new LeaveEnrollmentCommand(enroll.EnrollmentId);
        (await _fixture.SendAsync(command)).ShouldContainError(EnrollmentErrorCodes.SessionNotStarted);
        var before = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var days = before.Session!.Occurrences;
        _fixture.Now = days[0].StartsAt;
        var preview = (await _fixture.GetMemberEnrollmentsAsync()).Items.Single();
        preview.CanLeave.Should().BeTrue();
        preview.Session!.Occurrences.Where(day => day.AffectedByDeparture)
            .Should().ContainSingle().Which.Id.Should().Be(days[1].Id);

        (await _fixture.SendAsync(command)).ShouldBeSuccess();
        (await _fixture.SendAsync(command)).ShouldContainError(EnrollmentErrorCodes.NotActive);

        var detail = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var listed = (await _fixture.GetMemberEnrollmentsAsync()).Items.Single();
        foreach (var item in new[] { detail, listed })
        {
            item.Status.Should().Be("Left");
            item.LeftAt.Should().Be(_fixture.Now);
            item.CanLeave.Should().BeFalse();
            item.IsActive.Should().BeFalse();
            item.Session!.Access.Should().BeNull();
        }
    }

    /// <summary>AC-ENR-58. One moved class is declined at the start shown, and the enrollment goes on.</summary>
    [Fact]
    public async Task DeclineOccurrence_GivesOneSeatBack_AndBothReadsAgree()
    {
        var session = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = session, Seat = "Onsite" };
        _fixture.Now = Moments.Now.AddMinutes(-1);
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        _fixture.Now = Moments.Now;
        var agreed = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Session!.Occurrences[0];
        (await _fixture.SendAsync(AWeekLater(session, agreed.Id))).ShouldBeSuccess();
        var moved = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Session!.Occurrences.Single(day => day.Id == agreed.Id);
        moved.Should().BeEquivalentTo(new { AgreedStart = agreed.StartsAt, AgreedEnd = agreed.EndsAt, CanDecline = true });
        var decline = new DeclineOccurrenceCommand(enroll.EnrollmentId, agreed.Id, moved.StartsAt);

        (await _fixture.SendAsync(new DeclineOccurrenceCommand(enroll.EnrollmentId, agreed.Id, agreed.StartsAt)))
            .ShouldContainError(EnrollmentErrorCodes.ProposalChanged);
        (await _fixture.SendAsync(decline)).ShouldBeSuccess();
        (await _fixture.SendAsync(decline)).ShouldContainError(EnrollmentErrorCodes.OccurrenceDeclined);

        foreach (var read in new[]
                 {
                     (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!,
                     (await _fixture.GetMemberEnrollmentsAsync()).Items.Single()
                 })
        {
            read.Status.Should().Be("Confirmed");
            read.IsActive.Should().BeTrue();
            read.Session!.Occurrences.Single(day => day.Id == agreed.Id).Should().BeEquivalentTo(
                new { DeclinedAt = _fixture.Now, CanDecline = false, AgreedStart = agreed.StartsAt });
            read.Session.Occurrences.Single(day => day.Id != agreed.Id).DeclinedAt.Should().BeNull();
        }

        (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Participation!.Pending.Should().Be(1, "nobody waits for a class declined");

        var other = (await _fixture.ReadSessionAsync(session))!.Occurrences.Single(day => day.Id.Value != agreed.Id);
        await _fixture.PostponeWithoutDateAsync(session, other.Id.Value);
        (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.WithdrawalRefund.Should().Be(
            new WithdrawalRefundDto(544.50m, moved.StartsAt.AddDays(-7), false), "a class declined is still a class of the session (FIN-27)");
    }

    /// <summary>A message that names no enrollment or no class is refused before its handler.</summary>
    [Fact]
    public void DeclineOccurrence_RefusesAnEmptyIdentifier()
    {
        var validator = new DeclineOccurrenceCommandValidator();

        validator.Validate(new DeclineOccurrenceCommand(Guid.Empty, Guid.Empty, _fixture.Now)).Errors.Should().HaveCount(2);
        validator.Validate(new DeclineOccurrenceCommand(Guid.NewGuid(), Guid.NewGuid(), _fixture.Now)).IsValid.Should().BeTrue();
    }

    /// <summary>The owner's counts reflect current marks, even when there is no printable evidence.</summary>
    [Fact]
    public async Task ParticipationDistinguishesMissingMarksFromAbsences()
    {
        var session = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = session, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var enrollment = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var days = enrollment.Session!.Occurrences;
        async Task<ParticipationSummaryDto> ReadAsync() =>
            (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Participation!;
        async Task MarkAsync(string mark) =>
            (await _fixture.SendAsync(new RecordAttendanceMarkCommand
            {
                TrainingSessionId = session,
                TrainingOccurrenceId = days[0].Id,
                EnrollmentId = enroll.EnrollmentId,
                Mark = mark
            })).ShouldBeSuccess();

        enrollment.Participation!.Pending.Should().Be(2);
        _fixture.Now = days[0].EndsAt;
        (await ReadAsync()).Should().BeEquivalentTo(new { Unknown = 1, Absent = 0, Pending = 1 });
        (await _fixture.SendAsync(new OpenAttendanceSheetCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = days[0].Id
        })).ShouldBeSuccess();
        await MarkAsync("Absent");
        (await ReadAsync()).Should().BeEquivalentTo(new { Unknown = 0, Absent = 1, Pending = 1 });
        await MarkAsync("Late");
        _fixture.Now = days[1].EndsAt;
        (await ReadAsync()).Should().BeEquivalentTo(new { Present = 0, Late = 1, Absent = 0, Unknown = 1, Pending = 0 });
    }

    /// <summary>A mark needs confirmed teaching and the next copy reflects the latest correction.</summary>
    [Fact]
    public async Task StatementReflectsOnlyCurrentAttendance()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var session = await _fixture.APublishedSessionAsync();
        _fixture.NameTraining((await _fixture.ReadSessionAsync(session))!.TrainingId.Value, "Practical DDD");
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = session, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var day = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Session!.Occurrences.Single();

        async Task<AttendanceStatementDto?> ReadAsync() =>
            (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Statement;
        async Task MarkAsync(string mark) =>
            (await _fixture.SendAsync(new RecordAttendanceMarkCommand
            {
                TrainingSessionId = session,
                TrainingOccurrenceId = day.Id,
                EnrollmentId = enroll.EnrollmentId,
                Mark = mark
            })).ShouldBeSuccess();

        _fixture.Now = day.EndsAt;
        (await _fixture.SendAsync(new OpenAttendanceSheetCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day.Id
        })).ShouldBeSuccess();
        await MarkAsync("Present");
        (await ReadAsync()).Should().BeNull();
        (await _fixture.SendAsync(new CloseAttendanceSheetCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day.Id
        })).ShouldBeSuccess();
        var statement = (await ReadAsync())!;
        statement.ParticipantName.Should().Be("Ada Lovelace");
        statement.TrainingTitle.Should().Be("Practical DDD");
        statement.IssuedAt.Should().Be(_fixture.Now);
        var attested = statement.Occurrences.Should().ContainSingle().Which;
        attested.StartsAt.Should().Be(day.StartsAt);
        attested.Mark.Should().Be("Present");
        _fixture.Now = _fixture.Now.AddMinutes(1);
        (await ReadAsync())!.Revision.Should().Be(statement.Revision);

        await MarkAsync("Late");
        var corrected = (await ReadAsync())!;
        corrected.Revision.Should().NotBe(statement.Revision);
        corrected.Occurrences.Single().Mark.Should().Be("Late");
        corrected.Occurrences.Single().AttendedMinutes.Should().BeNull();
        var time = new AttendanceTimeRequest
        {
            ExpectedRevision = 0,
            Visits = [new() { From = day.StartsAt.AddMinutes(20), Until = day.EndsAt.AddMinutes(-30) }],
            Breaks = [new() { From = day.StartsAt.AddHours(1), Until = day.StartsAt.AddMinutes(75) }],
            ActualEnd = day.EndsAt
        };
        (await _fixture.SendAsync(new RecordAttendanceTimeCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day.Id,
            EnrollmentId = enroll.EnrollmentId,
            Time = time
        })).ShouldBeSuccess();
        var timed = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        timed.Statement!.Revision.Should().NotBe(corrected.Revision);
        timed.Statement.Occurrences.Single().AttendedMinutes.Should().Be(115);
        timed.Participation!.AttendedMinutes.Should().Be(115);
        await MarkAsync("Absent");
        (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Participation!.AttendedMinutes.Should().BeNull();
        (await ReadAsync()).Should().BeNull();
        await MarkAsync("Present");
        (await ReadAsync())!.Revision.Should().NotBe(statement.Revision);
        _fixture.NameAccount(_fixture.Member, "Ada", " ");
        (await ReadAsync()).Should().BeNull();
        _fixture.EraseMemberAccount();
        (await ReadAsync()).Should().BeNull();
    }

    /// <summary>Neither the administrator's saved link nor the trainer's roster can reveal a former member's case.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisciplineReads_StopAtAccountErasureOrEnrollmentExpiry(bool erase)
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var sessionId = await _fixture.APublishedSessionAsync();
        var enrolled = new EnrollInTrainingSessionCommand { TrainingSessionId = sessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enrolled)).ShouldBeSuccess();
        var before = (await _fixture.GetEnrollmentAsync(enrolled.EnrollmentId))!;
        _fixture.Now = before.Session!.Occurrences.Single().StartsAt;
        (await _fixture.SendAsync(new ExcludeEnrollmentCommand
        {
            TrainingSessionId = sessionId,
            EnrollmentId = enrolled.EnrollmentId,
            Motive = "DeathThreat",
            Explanation = "Private explanation"
        })).ShouldBeSuccess();

        _fixture.ActingForCenter = true;
        var expiry = _fixture.Now.AddMonths(24);
        _fixture.Now = expiry.AddTicks(-1);
        var visible = await _fixture.GetDisciplineCasesAsync();
        visible.Items.Single().Explanation.Should().Be("Private explanation");
        if (erase)
        {
            _fixture.EraseMemberAccount();
        }
        else
        {
            _fixture.Now = expiry;
        }

        var hidden = await _fixture.GetDisciplineCasesAsync();
        hidden.Items.Should().BeEmpty();
        hidden.TotalCount.Should().Be(0);
        _fixture.ActingForCenter = false;
        var roster = (await _fixture.GetParticipantsAsync(sessionId))!;
        if (erase)
        {
            roster.Items.Single().Discipline.Should().BeNull();
        }
        else
        {
            roster.Items.Should().BeEmpty();
        }

        var retained = (await _fixture.ReadEnrollmentAsync(enrolled.EnrollmentId))!;
        retained.ExclusionMotive!.Explanation.Should().Be("Private explanation");
        retained.AgreedPrice.AmountIncludingVat.Should().Be(544.50m);
    }

    /// <summary>Only a confirmed enrollment prevents the member from taking a competing seat.</summary>
    [Fact]
    public async Task Enroll_RefusesOverlapUntilWithdrawal()
    {
        var first = await _fixture.APublishedSessionAsync();
        _fixture.SignInAsAnotherTrainer();
        var second = await _fixture.APublishedSessionAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = first, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var competing = new EnrollInTrainingSessionCommand { TrainingSessionId = second, Seat = "Onsite" };

        (await _fixture.SendAsync(competing)).ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        (await _fixture.GetEnrollmentAsync(competing.EnrollmentId)).Should().BeNull();
        (await _fixture.SendAsync(new WithdrawEnrollmentCommand(enroll.EnrollmentId))).ShouldBeSuccess();
        (await _fixture.SendAsync(competing)).ShouldBeSuccess();
    }

    /// <summary>Exclusion takes effect immediately on both queries. Only administrators can reverse it.</summary>
    [Fact]
    public async Task Exclusion_StopsAccessAndShowsTheAmountOnBothQueries()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var sessionId = await _fixture.APublishedSessionAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = sessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var before = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var command = new ExcludeEnrollmentCommand
        {
            TrainingSessionId = sessionId,
            EnrollmentId = enroll.EnrollmentId,
            Motive = "PhysicalAssault",
            Explanation = "Incident witnessed in class"
        };
        (await _fixture.SendAsync(command, new InvalidOperationException())).ShouldContainError(EnrollmentErrorCodes.SessionNotStarted);
        _fixture.Now = before.Session!.Occurrences.Min(day => day.StartsAt);
        (await _fixture.SendAsync(command)).ShouldBeSuccess();

        var detail = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var page = await _fixture.GetMemberEnrollmentsAsync();
        foreach (var item in new[] { detail, page.Items.Single() })
        {
            item.Status.Should().Be("Excluded");
            item.ExcludedAt.Should().Be(_fixture.Now);
            item.ExclusionRefundDue.Should().Be(544.50m);
            item.FullRefundDue.Should().BeNull();
            item.Session!.Access.Should().BeNull();
            item.IsActive.Should().BeFalse();
        }

        (await _fixture.SendAsync(command)).ShouldContainError(EnrollmentErrorCodes.NotActive);
        var restore = new ReinstateEnrollmentCommand
        {
            TrainingSessionId = sessionId,
            EnrollmentId = enroll.EnrollmentId,
            Justification = "Wrong enrollment"
        };
        (await _fixture.SendAsync(restore)).ShouldContainError(EnrollmentErrorCodes.NotAuthorized);

        _fixture.ActingForCenter = true;
        var cases = await _fixture.GetDisciplineCasesAsync();
        cases.Items.Single().ExcludedAt.Should().Be(_fixture.Now);
        cases.Items.Single().RefundDue.Should().Be(544.50m);
        cases.Items.Single().CanPay.Should().BeFalse();
        (await _fixture.SendAsync(restore)).ShouldBeSuccess();
        var restored = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        restored.IsActive.Should().BeTrue();
        restored.ExclusionRefundDue.Should().BeNull();
        var original = (await _fixture.ReadEnrollmentAsync(enroll.EnrollmentId))!;
        original.CorrectedExclusions.Single().CorrectedBy.Should().Be(_fixture.Administrator);
    }

    /// <summary>
    /// Past the former end of a last class that awaits a new date, the roster and the administration's
    /// list both offer the decision, and the trainer's exclusion is stored (ENR-44, ENR-52, #380).
    /// </summary>
    [Fact]
    public async Task Exclusion_PastTheFormerEndOfAPostponedLastClass_IsOfferedOnBothReads_AndAccepted()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var (sessionId, enrollmentId, days) = await AnEnrollmentOverTwoDaysAsync();
        await _fixture.PostponeWithoutDateAsync(sessionId, days[1].Id);
        _fixture.Now = days[1].EndsAt;

        (await _fixture.GetParticipantsAsync(sessionId))!.Items.Single().Discipline.Should().BeEquivalentTo(new { InProgress = true });
        (await _fixture.GetDisciplineCasesAsync()).Items.Single().InProgress.Should().BeTrue();
        (await _fixture.SendAsync(new RecordReprimandCommand
        {
            TrainingSessionId = sessionId,
            EnrollmentId = enrollmentId,
            Severity = "Minor",
            Justification = "Recorded incident"
        })).ShouldBeSuccess();
        (await _fixture.SendAsync(Theft(sessionId, enrollmentId))).ShouldBeSuccess();

        var stored = (await _fixture.ReadEnrollmentAsync(enrollmentId))!;
        stored.Status.Should().Be(EnrollmentStatus.Excluded);
        stored.ExcludedAt.Should().Be(_fixture.Now);
        stored.Reprimands.Should().ContainSingle();
    }

    /// <summary>
    /// The former slot of a first class that awaits a new date begins nothing: neither read offers a
    /// decision the domain refuses before the next class starts, and nothing is saved (ENR-44, #380).
    /// </summary>
    [Fact]
    public async Task Exclusion_WhileOnlyAPostponedClassWentBy_IsOfferedOnNeitherRead_AndRefused()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var (sessionId, enrollmentId, days) = await AnEnrollmentOverTwoDaysAsync();
        await _fixture.PostponeWithoutDateAsync(sessionId, days[0].Id);
        _fixture.Now = days[0].EndsAt;

        (await _fixture.GetParticipantsAsync(sessionId))!.Items.Single().Discipline.Should().BeNull();
        (await _fixture.GetDisciplineCasesAsync()).Items.Single().InProgress.Should().BeFalse();
        (await _fixture.SendAsync(Theft(sessionId, enrollmentId), new InvalidOperationException()))
            .ShouldContainError(EnrollmentErrorCodes.SessionNotStarted);
    }

    /// <summary>
    /// AC-ENR-86. Monday 15 and Friday 19 March, the Friday postponed without a new date and the
    /// participant excluded on Wednesday 17: both reads name the Monday and the Wednesday, and carry
    /// no end of the session (ENR-105).
    /// </summary>
    [Fact]
    public async Task ExclusionFacts_WithAPostponedLastClass_NameTheStartAndTheDecision_AndNoEnd()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var (sessionId, enrollmentId, days) = await AnEnrollmentOverTwoDaysAsync(new DateOnly(2027, 3, 19));
        await _fixture.PostponeWithoutDateAsync(sessionId, days[1].Id);
        _fixture.Now = days[0].StartsAt.AddDays(2);
        (await _fixture.SendAsync(Theft(sessionId, enrollmentId))).ShouldBeSuccess();

        ShouldName((await _fixture.GetParticipantsAsync(sessionId))!.Items.Single().Discipline!, days[0].StartsAt, _fixture.Now);
        ShouldName((await _fixture.GetDisciplineCasesAsync()).Items.Single(), days[0].StartsAt, _fixture.Now);
    }

    /// <summary>
    /// ENR-52, ENR-105. The session begins with its first class that has a date: the former slot of a
    /// postponed first class is never given as its start.
    /// </summary>
    [Fact]
    public async Task ExclusionFacts_WithAPostponedFirstClass_StartWithTheNextOne()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var (sessionId, enrollmentId, days) = await AnEnrollmentOverTwoDaysAsync(new DateOnly(2027, 3, 19));
        await _fixture.PostponeWithoutDateAsync(sessionId, days[0].Id);
        _fixture.Now = days[1].StartsAt.AddHours(1);
        (await _fixture.SendAsync(Theft(sessionId, enrollmentId))).ShouldBeSuccess();

        ShouldName((await _fixture.GetParticipantsAsync(sessionId))!.Items.Single().Discipline!, days[1].StartsAt, _fixture.Now);
        ShouldName((await _fixture.GetDisciplineCasesAsync()).Items.Single(), days[1].StartsAt, _fixture.Now);
    }

    /// <summary>ENR-52, ENR-105. While every class awaits a new date, the session has no start to name.</summary>
    [Fact]
    public async Task ExclusionFacts_WhileEveryClassAwaitsANewDate_NameNoStart()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var (sessionId, _, days) = await AnEnrollmentOverTwoDaysAsync(new DateOnly(2027, 3, 19));
        await _fixture.PostponeWithoutDateAsync(sessionId, days[0].Id);
        await _fixture.PostponeWithoutDateAsync(sessionId, days[1].Id);

        ShouldName((await _fixture.GetDisciplineCasesAsync()).Items.Single(), null, null);
    }

    // Read as JSON, so that a member the contract no longer carries can be looked for.
    private static void ShouldName(DisciplineCaseDto facts, DateTimeOffset? start, DateTimeOffset? decision)
    {
        var json = JsonSerializer.SerializeToElement(facts);
        json.GetProperty("StartsAt").Deserialize<DateTimeOffset?>().Should().Be(start);
        json.GetProperty("ExcludedAt").Deserialize<DateTimeOffset?>().Should().Be(decision);
        json.TryGetProperty("EndsAt", out _).Should().BeFalse("an exclusion has no end date");
    }

    /// <summary>
    /// Past the former start of a class that awaits a new date, the roster offers the refusal the
    /// domain accepts, until the instant before the next class starts (ENR-35, ENR-52, #386).
    /// </summary>
    [Fact]
    public async Task Refusal_PastTheFormerStartOfAPostponedClass_IsOffered_UntilTheNextOneStarts()
    {
        var (sessionId, enrollmentId, days) = await AnEnrollmentOverTwoDaysAsync();
        await _fixture.PostponeWithoutDateAsync(sessionId, days[0].Id);

        _fixture.Now = days[1].StartsAt;
        (await _fixture.GetParticipantsAsync(sessionId))!.Items.Single().CanRefuse.Should().BeFalse();
        (await _fixture.SendAsync(Refusal(sessionId, enrollmentId), new InvalidOperationException()))
            .ShouldContainError(EnrollmentErrorCodes.SessionStarted);

        _fixture.Now = days[1].StartsAt.AddTicks(-1);
        (await _fixture.GetParticipantsAsync(sessionId))!.Items.Single().CanRefuse.Should().BeTrue();
        _fixture.Now = days[0].StartsAt;
        (await _fixture.GetParticipantsAsync(sessionId))!.Items.Single().CanRefuse.Should().BeTrue();
        (await _fixture.SendAsync(Refusal(sessionId, enrollmentId))).ShouldBeSuccess();
        (await _fixture.ReadEnrollmentAsync(enrollmentId))!.Status.Should().Be(EnrollmentStatus.Refused);
    }

    /// <summary>With every class awaiting a new date none has begun, so the refusal stays offered (ENR-53, #386).</summary>
    [Fact]
    public async Task Refusal_WhileEveryClassAwaitsANewDate_IsOffered()
    {
        var (sessionId, _, days) = await AnEnrollmentOverTwoDaysAsync();
        foreach (var day in days)
        {
            await _fixture.PostponeWithoutDateAsync(sessionId, day.Id);
        }

        _fixture.Now = days[1].EndsAt;

        (await _fixture.GetParticipantsAsync(sessionId))!.Items.Single().CanRefuse.Should().BeTrue();
    }

    /// <summary>
    /// A colleague who covers a class reads the roster during it and is never offered a refusal, which
    /// belongs to the session's own trainer, even while the class awaits a teacher (ENR-35, #386).
    /// </summary>
    [Fact]
    public async Task Refusal_IsNeverOfferedToAColleagueWhoCoversAClass()
    {
        var (sessionId, enrollmentId, days) = await AnEnrollmentOverTwoDaysAsync();
        await _fixture.LeaveCoverUnansweredAsync(sessionId, days[0].Id, _fixture.SignInAsAnotherTrainer());
        _fixture.Now = days[0].StartsAt;

        (await _fixture.GetParticipantsAsync(sessionId))!.Items.Single().CanRefuse.Should().BeFalse();
        (await _fixture.SendAsync(Refusal(sessionId, enrollmentId))).ShouldContainError(ErrorCodes.NotFound);
    }

    private static RefuseEnrollmentCommand Refusal(Guid sessionId, Guid enrollmentId) => new()
    {
        TrainingSessionId = sessionId,
        EnrollmentId = enrollmentId,
        Motive = "ArrivesLate"
    };

    // A confirmed enrollment in a session of two days, read the day before the first one.
    private async Task<(Guid SessionId, Guid EnrollmentId, EnrollmentOccurrenceDto[] Days)> AnEnrollmentOverTwoDaysAsync(DateOnly? secondDay = null)
    {
        var sessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync(secondDay: secondDay);
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = sessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var enrolled = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        EnrollmentOccurrenceDto[] days = [.. enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt)];
        _fixture.Now = days[0].StartsAt.AddDays(-1);

        return (sessionId, enroll.EnrollmentId, days);
    }

    private static ExcludeEnrollmentCommand Theft(Guid sessionId, Guid enrollmentId) => new()
    {
        TrainingSessionId = sessionId,
        EnrollmentId = enrollmentId,
        Motive = "Theft",
        Explanation = "Incident witnessed in class"
    };

    /// <summary>The clock hides the expired row from member and trainer queries without deleting it.</summary>
    [Fact]
    public async Task RetentionHidesMemberHistoryAndRosterBeforeCleanup()
    {
        var sessionId = await _fixture.APublishedSessionAsync();
        var command = new EnrollInTrainingSessionCommand { TrainingSessionId = sessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(command)).ShouldBeSuccess();
        var enrolled = (await _fixture.GetEnrollmentAsync(command.EnrollmentId))!;
        var deadline = enrolled.Session!.Occurrences.Max(day => day.EndsAt).AddMonths(24);
        _fixture.Now = deadline.AddSeconds(-1);
        (await _fixture.GetMemberEnrollmentsAsync()).TotalCount.Should().Be(1);

        _fixture.Now = deadline;
        (await _fixture.GetEnrollmentAsync(command.EnrollmentId)).Should().BeNull();
        (await _fixture.GetMemberEnrollmentsAsync()).TotalCount.Should().Be(0);
        (await _fixture.GetParticipantsAsync(sessionId))!.TotalCount.Should().Be(0);
        (await _fixture.ReadEnrollmentAsync(command.EnrollmentId)).Should().NotBeNull();
    }

    /// <summary>Both member reads show the full amount owed on a cancellation before the first start.</summary>
    [Fact]
    public async Task BeforeTheFirstStart_CancellationShowsTheRefundOnBothReads()
    {
        var id = await _fixture.ACanceledEnrollmentAsync();

        var detail = (await _fixture.GetEnrollmentAsync(id))!;
        var page = await _fixture.GetMemberEnrollmentsAsync();

        detail.FullRefundDue.Should().Be(544.50m);
        page.Items.Should().ContainSingle().Which.FullRefundDue.Should().Be(detail.FullRefundDue);
    }

    /// <summary>Both member reads show the undelivered share for either end of a session.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PartialRefund_AppearsOnBothReadsAfterCancellationOrCompletion(bool canceled)
    {
        var id = await _fixture.APartlyDeliveredEnrollmentAsync(canceled);

        var detail = (await _fixture.GetEnrollmentAsync(id))!;
        var page = await _fixture.GetMemberEnrollmentsAsync();

        foreach (var item in new[] { detail, page.Items.Single() })
        {
            item.PartialRefundDue.Should().Be(272.25m);
            item.FullRefundDue.Should().BeNull();
            item.RefundPending.Should().BeFalse();
            item.Status.Should().Be(canceled ? "Canceled" : "Confirmed");
        }
    }

    /// <summary>The last end cuts off access even before the attendance worker completes the session.</summary>
    [Fact]
    public async Task AtTheLastEnd_ConfirmedHistoryLosesAccessOnBothReads()
    {
        var sessionId = await _fixture.APublishedSessionAsync();
        var command = new EnrollInTrainingSessionCommand { TrainingSessionId = sessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(command)).ShouldBeSuccess();
        var enrolled = (await _fixture.GetEnrollmentAsync(command.EnrollmentId))!;
        enrolled.Session!.Access.Should().NotBeNull();
        _fixture.Now = enrolled.Session.Occurrences.Max(day => day.EndsAt);

        var detail = (await _fixture.GetEnrollmentAsync(command.EnrollmentId))!;
        var page = await _fixture.GetMemberEnrollmentsAsync();

        foreach (var history in new[] { detail, page.Items.Single() })
        {
            history.Status.Should().Be(EnrollmentStatus.Confirmed.Name);
            history.IsActive.Should().BeFalse();
            history.Session!.Status.Should().Be("Published");
            history.Session.Access.Should().BeNull();
        }

        enrolled.IsActive.Should().BeTrue();
    }

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// An enrollment is stored under the identifier its command carries, confirmed at the session's
    /// price, and its participant reads it back.
    /// </summary>
    [Fact]
    public async Task Enroll_StoresTheEnrollmentTheCommandNames()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var command = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };

        (await _fixture.SendAsync(command)).ShouldBeSuccess();

        var read = await _fixture.GetEnrollmentAsync(command.EnrollmentId);
        read!.Status.Should().Be(EnrollmentStatus.Confirmed.Name);
        read.AgreedPrice.AmountIncludingVat.Should().Be(544.5m);
        (await _fixture.ReadSessionAsync(trainingSessionId))!.Occupancy.Onsite.Should().Be(1);
    }

    /// <summary>
    /// An enrollment keeps the title its training carried when the seat was taken: a rename leaves
    /// it and shows beside it as the session's present title, and whoever enrolls after the rename
    /// keeps the new one and reads nobody else's (ENR-49, ADR 0185).
    /// </summary>
    [Fact]
    public async Task MyEnrollments_KeepTheTitleEnrolledUnder_WhenTheTrainingIsRenamed()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var trainingId = (await _fixture.ReadSessionAsync(trainingSessionId))!.TrainingId.Value;
        _fixture.NameTraining(trainingId, "Practical DDD");
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var enrolled = await _fixture.GetEnrollmentAsync(enroll.EnrollmentId);

        _fixture.NameTraining(trainingId, "Advanced DDD");

        var read = await _fixture.GetEnrollmentAsync(enroll.EnrollmentId);
        var listed = (await _fixture.GetMemberEnrollmentsAsync()).Items.Single();
        enrolled!.AgreedTitle.Should().Be("Practical DDD");
        foreach (var enrollment in new[] { read!, listed })
        {
            enrollment.AgreedTitle.Should().Be("Practical DDD");
            enrollment.Session!.TrainingTitle.Should().Be("Advanced DDD");
            enrollment.Session.TrainingIsOnOffer.Should().BeTrue();
        }

        _fixture.SignInAsAnotherMember();
        (await _fixture.SendAsync(new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" }))
            .ShouldBeSuccess();
        (await _fixture.GetMemberEnrollmentsAsync())
            .Items.Should().ContainSingle().Which.AgreedTitle.Should().Be("Advanced DDD");
    }

    /// <summary>
    /// A training taken off the catalog, then deleted, leaves the enrollment its title. Off the
    /// offer, the Catalog still states the present title; deleted, it states none, which is how a
    /// member's history tells the two apart (ENR-50, ADR 0185).
    /// </summary>
    [Fact]
    public async Task MyEnrollments_KeepTheTitleEnrolledUnder_WhenTheTrainingLeavesTheCatalog()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var trainingId = (await _fixture.ReadSessionAsync(trainingSessionId))!.TrainingId.Value;
        _fixture.NameTraining(trainingId, "Practical DDD");
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();

        _fixture.TakeTrainingOffTheOffer(trainingId);

        var offTheOffer = await _fixture.GetEnrollmentAsync(enroll.EnrollmentId);
        offTheOffer!.AgreedTitle.Should().Be("Practical DDD");
        offTheOffer.Session!.TrainingTitle.Should().Be("Practical DDD");
        offTheOffer.Session.TrainingIsOnOffer.Should().BeFalse();

        _fixture.DeleteTraining(trainingId);

        var read = await _fixture.GetEnrollmentAsync(enroll.EnrollmentId);
        var listed = (await _fixture.GetMemberEnrollmentsAsync()).Items.Single();
        foreach (var enrollment in new[] { read!, listed })
        {
            enrollment.AgreedTitle.Should().Be("Practical DDD");
            enrollment.Session!.TrainingTitle.Should().BeNull();
            enrollment.Session.TrainingIsOnOffer.Should().BeFalse();
        }
    }

    /// <summary>
    /// A training the administration withholds is said to be withheld on both of the member's
    /// reads, beside the title enrolled under, until it is released. One on offer is not, and
    /// neither is one its trainer took off the offer or one released since: the word says the
    /// administration's decision and nothing else (ENR-50, ADR 0187).
    /// </summary>
    [Fact]
    public async Task MyEnrollments_SayThatTheTrainingIsWithheld_UntilItIsReleased()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var trainingId = (await _fixture.ReadSessionAsync(trainingSessionId))!.TrainingId.Value;
        _fixture.NameTraining(trainingId, "Practical DDD");
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!
            .Session!.TrainingIsWithheld.Should().BeFalse("a training on offer is not withheld");

        _fixture.TakeTrainingOffTheOffer(trainingId);

        (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!
            .Session!.TrainingIsWithheld.Should().BeFalse("its trainer withdrew it, and nobody withheld it");

        _fixture.WithholdTraining(trainingId);

        var read = await _fixture.GetEnrollmentAsync(enroll.EnrollmentId);
        var listed = (await _fixture.GetMemberEnrollmentsAsync()).Items.Single();
        foreach (var enrollment in new[] { read!, listed })
        {
            enrollment.AgreedTitle.Should().Be("Practical DDD");
            enrollment.Session!.TrainingTitle.Should().Be("Practical DDD");
            enrollment.Session.TrainingIsOnOffer.Should().BeFalse();
            enrollment.Session.TrainingIsWithheld.Should().BeTrue();
        }

        _fixture.ReleaseTraining(trainingId);

        var released = await _fixture.GetEnrollmentAsync(enroll.EnrollmentId);
        released!.Session!.TrainingIsWithheld.Should().BeFalse();
        released.Session.TrainingIsOnOffer.Should().BeFalse("a released training is its owner's to publish again");
    }

    /// <summary>
    /// A refused participant reads which trainer to write to on both of their reads while that trainer
    /// has a public page, and nothing once they have none. The refusal itself is still read
    /// (ENR-107, ADR 0208).
    /// </summary>
    [Fact]
    public async Task MyEnrollments_NameTheRefusingTrainer_OnlyWhileTheyHaveAPublicPage()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        (await _fixture.SendAsync(Refusal(trainingSessionId, enroll.EnrollmentId))).ShouldBeSuccess();

        foreach (var enrollment in await BothMemberReadsAsync(enroll.EnrollmentId))
        {
            enrollment.Status.Should().Be("Refused");
            enrollment.RefusedByTrainerId.Should().Be(_fixture.Caller.Value);
        }

        _fixture.TakeDownThePageOf(_fixture.Caller);

        foreach (var enrollment in await BothMemberReadsAsync(enroll.EnrollmentId))
        {
            enrollment.Status.Should().Be("Refused");
            enrollment.RefusedAt.Should().NotBeNull();
            enrollment.FullRefundDue.Should().Be(544.50m);
            enrollment.RefusedByTrainerId.Should().BeNull("a link to a trainer without a public page leads nowhere");
        }
    }

    // The page of the member's enrollments, which holds this one alone, then the enrollment itself.
    private async Task<EnrollmentDto[]> BothMemberReadsAsync(Guid enrollmentId)
        => [(await _fixture.GetMemberEnrollmentsAsync()).Items.Single(), (await _fixture.GetEnrollmentAsync(enrollmentId))!];

    /// <summary>
    /// A training the Catalog does not name is no reason to refuse the seat: the enrollment is taken
    /// and keeps no title (ENR-49).
    /// </summary>
    [Fact]
    public async Task Enroll_InATrainingTheCatalogDoesNotName_TakesTheSeat_AndKeepsNoTitle()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var command = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };

        (await _fixture.SendAsync(command)).ShouldBeSuccess();

        var read = await _fixture.GetEnrollmentAsync(command.EnrollmentId);
        read!.Status.Should().Be(EnrollmentStatus.Confirmed.Name);
        read.AgreedTitle.Should().BeNull();
        read.Session!.TrainingTitle.Should().BeNull();
        (await _fixture.ReadEnrollmentAsync(command.EnrollmentId))!.AgreedTitle.Should().BeNull();
        (await _fixture.ReadSessionAsync(trainingSessionId))!.Occupancy.Onsite.Should().Be(1);
    }

    /// <summary>
    /// The longest title the Catalog accepts is kept whole. A longer one, which only a Catalog whose
    /// bound had moved could state, is not kept, and the seat is taken all the same (ENR-49).
    /// </summary>
    /// <param name="length">How long the Catalog's title is.</param>
    /// <param name="kept">Whether the enrollment keeps it.</param>
    [Theory]
    [InlineData(AgreedTitle.MaximumLength, true)]
    [InlineData(AgreedTitle.MaximumLength + 1, false)]
    public async Task Enroll_KeepsATitleWithinItsBound_AndNoneBeyondIt(int length, bool kept)
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var title = new string('d', length);
        _fixture.NameTraining((await _fixture.ReadSessionAsync(trainingSessionId))!.TrainingId.Value, title);
        var command = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };

        (await _fixture.SendAsync(command)).ShouldBeSuccess();

        var read = await _fixture.GetEnrollmentAsync(command.EnrollmentId);
        read!.Status.Should().Be(EnrollmentStatus.Confirmed.Name);
        read.AgreedTitle.Should().Be(kept ? title : null);
        read.Session!.TrainingTitle.Should().Be(title);
        var stored = (await _fixture.ReadEnrollmentAsync(command.EnrollmentId))!.AgreedTitle;
        (stored?.Value).Should().Be(kept ? title : null);
    }

    /// <summary>A seat the session does not offer is refused, and nothing is stored.</summary>
    [Fact]
    public async Task Enroll_InASeatTheSessionDoesNotOffer_IsRefused()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var command = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Remote" };

        (await _fixture.SendAsync(command)).ShouldBeFailure();

        (await _fixture.ReadEnrollmentAsync(command.EnrollmentId)).Should().BeNull();
    }

    /// <summary>A trainer does not enroll in a session of their own; elsewhere they do.</summary>
    [Fact]
    public async Task Enroll_AsTheSessionsTrainer_IsRefused()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        _fixture.MemberAsTrainer = _fixture.Caller;

        var result = await _fixture.SendAsync(
            new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" });

        result.ShouldContainError(EnrollmentErrorCodes.OwnSession);
    }

    /// <summary>A member whose address is not verified is refused.</summary>
    [Fact]
    public async Task Enroll_WithAnUnverifiedAddress_IsRefused()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        _fixture.MemberIsVerified = false;

        var result = await _fixture.SendAsync(
            new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" });

        result.ShouldContainError(EnrollmentErrorCodes.UnverifiedParticipant);
    }

    /// <summary>
    /// A race lost to another request on the session answers a conflict rather than an error.
    /// </summary>
    [Fact]
    public async Task Enroll_LosingTheRaceForTheSeat_AnswersAConflict()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();

        var result = await _fixture.SendAsync(
            new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" },
            saveFails: new ConcurrencyConflictException("The session changed.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>
    /// FIN-26, FIN-27, FIN-29. Both queries announce the refund until the deadline, that instant included. A member
    /// who still counts on it afterward is refused and keeps their seat, and one who does not withdraws without it.
    /// </summary>
    /// <param name="ticksFromTheDeadline">When the member withdraws, counted from the refund deadline.</param>
    /// <param name="refunded">Whether the withdrawal is refunded.</param>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task Withdraw_AroundTheRefundDeadline_GivesWhatBothReadsAnnounced(long ticksFromTheDeadline, bool refunded)
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var deadline = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Session!.Occurrences.Single().StartsAt.AddDays(-7);
        _fixture.Now = deadline.AddTicks(ticksFromTheDeadline);

        foreach (var read in await ReadBothWaysAsync())
        {
            read.WithdrawalRefund.Should().Be(new WithdrawalRefundDto(refunded ? 544.50m : null, deadline, false));
            read.FullRefundDue.Should().BeNull("nothing is owed before the withdrawal");
        }

        var expectingARefundResult = await _fixture.SendAsync(new WithdrawEnrollmentCommand(enroll.EnrollmentId, refundExpected: true));
        if (!refunded)
        {
            expectingARefundResult.ShouldContainError(EnrollmentErrorCodes.RefundNoLongerDue);
            (await _fixture.ReadEnrollmentAsync(enroll.EnrollmentId))!.Status.Should().Be(EnrollmentStatus.Confirmed);
            (await _fixture.ReadSessionAsync(trainingSessionId))!.Occupancy.Total.Should().Be(1);
            (await _fixture.SendAsync(new WithdrawEnrollmentCommand(enroll.EnrollmentId))).ShouldBeSuccess();
        }
        else
        {
            expectingARefundResult.ShouldBeSuccess();
        }

        foreach (var read in await ReadBothWaysAsync())
        {
            read.Status.Should().Be("Withdrawn");
            read.FullRefundDue.Should().Be(refunded ? 544.50m : null);
            read.WithdrawalRefund.Should().BeNull();
        }

        async Task<EnrollmentDto[]> ReadBothWaysAsync() =>
            [(await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!, (await _fixture.GetMemberEnrollmentsAsync()).Items.Single()];
    }

    /// <summary>
    /// FIN-29. A member who changes session counting on a refund that is no longer kept is refused, and neither
    /// session changes. Told of none, they change session.
    /// </summary>
    [Fact]
    public async Task Transfer_CountingOnARefundNoLongerDue_ChangesNeitherSession()
    {
        var (source, destination) = await _fixture.TransferSessionsAsync(refundEndsFirst: true);
        var original = new EnrollInTrainingSessionCommand { TrainingSessionId = source, Seat = "Onsite" };
        (await _fixture.SendAsync(original)).ShouldBeSuccess();
        var enrollment = (await _fixture.GetEnrollmentAsync(original.EnrollmentId))!;
        _fixture.Now = enrollment.WithdrawalRefund!.Deadline!.Value.AddTicks(1);
        var offers = await _fixture.GetOfferedSessionsAsync(enrollment.Session!.TrainingId);
        EnrollInTrainingSessionCommand Transfer(bool refundExpected) => new()
        {
            TrainingSessionId = destination,
            Seat = "Remote",
            TransferFromEnrollmentId = original.EnrollmentId,
            ReviewedOffer = offers.Items.Single(item => item.Id == destination).OfferRevision,
            RefundExpected = refundExpected
        };

        (await _fixture.SendAsync(Transfer(refundExpected: true))).ShouldContainError(EnrollmentErrorCodes.RefundNoLongerDue);

        (await _fixture.ReadEnrollmentAsync(original.EnrollmentId))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await _fixture.ReadSessionAsync(source))!.Occupancy.Total.Should().Be(1);
        (await _fixture.ReadSessionAsync(destination))!.Occupancy.Total.Should().Be(0);
        var accepted = Transfer(refundExpected: false);
        (await _fixture.SendAsync(accepted)).ShouldBeSuccess();
        (await _fixture.ReadEnrollmentAsync(accepted.EnrollmentId))!.RefundLostByTransfer.Should().BeTrue();
    }

    /// <summary>FIN-28. After a transfer made too late the member reads why nothing is refunded, and withdraws without it.</summary>
    [Fact]
    public async Task Withdraw_AfterATransferMadeTooLate_RefundsNothing()
    {
        var (left, held) = await _fixture.TransferredTooLateAsync();

        var before = (await _fixture.GetEnrollmentAsync(held))!;
        (await _fixture.SendAsync(new WithdrawEnrollmentCommand(held, refundExpected: true)))
            .ShouldContainError(EnrollmentErrorCodes.RefundNoLongerDue);
        (await _fixture.SendAsync(new WithdrawEnrollmentCommand(held))).ShouldBeSuccess();
        var history = await _fixture.GetMemberEnrollmentsAsync();

        before.WithdrawalRefund.Should().Be(new WithdrawalRefundDto(null, null, true));
        history.Items.Select(item => item.Id).Should().BeEquivalentTo([left, held]);
        history.Items.Should().OnlyContain(item => item.Status == "Withdrawn" && item.FullRefundDue == null);
    }

    /// <summary>FIN-27. With no date left to count from, the query announces the refund without a deadline.</summary>
    [Fact]
    public async Task Withdraw_WhileEveryDayAwaitsANewDate_IsRefunded()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var day = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Session!.Occurrences.Single();
        _fixture.Now = day.StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(trainingSessionId, day.Id);

        var before = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        (await _fixture.SendAsync(new WithdrawEnrollmentCommand(enroll.EnrollmentId, refundExpected: true))).ShouldBeSuccess();
        var after = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;

        before.WithdrawalRefund.Should().Be(new WithdrawalRefundDto(544.50m, null, false));
        after.FullRefundDue.Should().Be(544.50m);
    }

    /// <summary>
    /// A withdrawal gives the seat back and keeps the enrollment, which the member's list still shows.
    /// </summary>
    [Fact]
    public async Task Withdraw_GivesTheSeatBack_AndTheListKeepsIt()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();

        (await _fixture.SendAsync(new WithdrawEnrollmentCommand(enroll.EnrollmentId))).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(trainingSessionId))!.Occupancy.Total.Should().Be(0);
        var page = await _fixture.GetMemberEnrollmentsAsync();
        page.Items.Should().ContainSingle().Which.Status.Should().Be(EnrollmentStatus.Withdrawn.Name);
    }

    /// <summary>
    /// A day postponed without a new date has no start left to reach. Past its former start both
    /// reads still say the enrollment is active and the day postponed, and the session begins with
    /// the next day: a withdrawal one second before it gives the seat back on every day, and one at
    /// that very instant is refused and keeps it (ENR-10, ENR-11, #309).
    /// </summary>
    /// <param name="secondsBeforeTheNextStart">How long before the next day starts the member withdraws.</param>
    /// <param name="accepted">Whether the withdrawal is accepted.</param>
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task Withdraw_BesideAPostponedDay_IsAcceptedOnlyBeforeTheNextStart(int secondsBeforeTheNextStart, bool accepted)
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var enrolled = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(trainingSessionId, days[0].Id);
        _fixture.Now = days[1].StartsAt.AddSeconds(-secondsBeforeTheNextStart);

        var detail = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var page = await _fixture.GetMemberEnrollmentsAsync();
        var result = await _fixture.SendAsync(new WithdrawEnrollmentCommand(enroll.EnrollmentId));

        foreach (var read in new[] { detail, page.Items.Single() })
        {
            read.IsActive.Should().BeTrue();
            read.Session!.Occurrences.OrderBy(day => day.StartsAt).Select(day => day.Postponed).Should().Equal(true, false);
        }

        var stored = (await _fixture.ReadEnrollmentAsync(enroll.EnrollmentId))!;
        var seatsTaken = await OnsiteSeatsByDayAsync(trainingSessionId);
        if (accepted)
        {
            result.ShouldBeSuccess();
            stored.Status.Should().Be(EnrollmentStatus.Withdrawn);
            stored.WithdrawnAt.Should().Be(_fixture.Now);
            seatsTaken.Should().Equal(0, 0);
        }
        else
        {
            result.ShouldContainError(EnrollmentErrorCodes.SessionStarted);
            stored.Status.Should().Be(EnrollmentStatus.Confirmed);
            seatsTaken.Should().Equal(1, 1);
        }
    }

    /// <summary>
    /// With every day postponed without a new date nothing is left to attend. From inside the first
    /// former slot to long after the last former end, both queries say the seat is held and awaits
    /// new dates, never that the enrollment is active or its session over, and give no way in.
    /// Nothing has begun, so the seat can still be given back, on every day (ENR-52, ENR-10, #310).
    /// </summary>
    /// <param name="hoursFromTheLastFormerEnd">When the member reads, counted from the last former end.</param>
    [Theory]
    [InlineData(-26)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(24 * 30)]
    public async Task EveryDayPostponed_HoldsTheSeatWithoutAccess_AndLeavesWithdrawalOpen(int hoursFromTheLastFormerEnd)
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var enrolled = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(trainingSessionId, days[0].Id);
        await _fixture.PostponeWithoutDateAsync(trainingSessionId, days[1].Id);
        _fixture.Now = days[1].EndsAt.AddHours(hoursFromTheLastFormerEnd);

        var detail = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var page = await _fixture.GetMemberEnrollmentsAsync();

        foreach (var read in new[] { detail, page.Items.Single() })
        {
            read.Status.Should().Be(EnrollmentStatus.Confirmed.Name);
            read.IsActive.Should().BeFalse();
            read.AwaitsNewDates.Should().BeTrue();
            read.Session!.Status.Should().Be("Published");
            read.Session.Access.Should().BeNull();
            read.Session.Occurrences.Select(day => day.Postponed).Should().Equal(true, true);
        }

        (await _fixture.SendAsync(new WithdrawEnrollmentCommand(enroll.EnrollmentId))).ShouldBeSuccess();

        var stored = (await _fixture.ReadEnrollmentAsync(enroll.EnrollmentId))!;
        stored.Status.Should().Be(EnrollmentStatus.Withdrawn);
        stored.WithdrawnAt.Should().Be(_fixture.Now);
        (await OnsiteSeatsByDayAsync(trainingSessionId)).Should().Equal(0, 0);
        var afterwards = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        afterwards.AwaitsNewDates.Should().BeFalse();
        afterwards.IsActive.Should().BeFalse();
    }

    /// <summary>
    /// A day that keeps its date keeps the enrollment active until that day ends, whatever the former
    /// slot of the postponed day beside it. At that very instant the seat awaits new dates instead of
    /// reading as a session that is over, access stops, and the seat is kept because the session
    /// has begun (ENR-52, ENR-42, ENR-11, #310).
    /// </summary>
    /// <param name="postponeTheFirstDay">Whether the first day is the postponed one, or the second.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADayThatKeepsItsDate_KeepsTheEnrollmentActiveUntilItEnds_ThenTheSeatAwaitsNewDates(bool postponeTheFirstDay)
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var enrolled = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        var (postponed, kept) = postponeTheFirstDay ? (days[0], days[1]) : (days[1], days[0]);
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(trainingSessionId, postponed.Id);

        _fixture.Now = kept.EndsAt.AddTicks(-1);
        var before = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var pageBefore = await _fixture.GetMemberEnrollmentsAsync();
        _fixture.Now = kept.EndsAt;
        var after = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var pageAfter = await _fixture.GetMemberEnrollmentsAsync();
        var result = await _fixture.SendAsync(new WithdrawEnrollmentCommand(enroll.EnrollmentId));

        foreach (var read in new[] { before, pageBefore.Items.Single() })
        {
            read.IsActive.Should().BeTrue();
            read.AwaitsNewDates.Should().BeFalse();
            read.Session!.Access!.Street.Should().Be("Rue de la Loi 16");
        }

        foreach (var read in new[] { after, pageAfter.Items.Single() })
        {
            read.Status.Should().Be(EnrollmentStatus.Confirmed.Name);
            read.IsActive.Should().BeFalse();
            read.AwaitsNewDates.Should().BeTrue();
            read.Session!.Status.Should().Be("Published");
            read.Session.Access.Should().BeNull();
        }

        result.ShouldContainError(EnrollmentErrorCodes.SessionStarted);
        (await _fixture.ReadEnrollmentAsync(enroll.EnrollmentId))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await OnsiteSeatsByDayAsync(trainingSessionId)).Should().Equal(1, 1);
    }

    /// <summary>
    /// A new date makes a postponed day an appointment again: the enrollment is active until that
    /// day ends, with the way in for the seat held on it, while the other day still awaits its own
    /// date and takes the seat back to waiting once the dated one is over (ENR-54, #310).
    /// </summary>
    [Fact]
    public async Task OnceADayHasItsNewDate_TheEnrollmentIsActiveAgain_WhileTheOtherDayStillAwaitsItsOwn()
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var days = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(trainingSessionId, days[0].Id);
        await _fixture.PostponeWithoutDateAsync(trainingSessionId, days[1].Id);
        _fixture.Now = days[1].EndsAt.AddDays(2);

        (await _fixture.SendAsync(AWeekLater(trainingSessionId, days[0].Id))).ShouldBeSuccess();

        var active = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var pageActive = await _fixture.GetMemberEnrollmentsAsync();
        _fixture.Now = days[0].EndsAt.AddDays(7);
        var waiting = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var pageWaiting = await _fixture.GetMemberEnrollmentsAsync();

        foreach (var read in new[] { active, pageActive.Items.Single() })
        {
            read.IsActive.Should().BeTrue();
            read.AwaitsNewDates.Should().BeFalse();
            read.Session!.Access!.Street.Should().Be("Rue de la Loi 16");
            read.Session.Occurrences.Should().BeEquivalentTo(
            [
                new { days[0].Id, StartsAt = days[0].StartsAt.AddDays(7), Postponed = false },
                new { days[1].Id, days[1].StartsAt, Postponed = true }
            ]);
        }

        foreach (var read in new[] { waiting, pageWaiting.Items.Single() })
        {
            read.Status.Should().Be(EnrollmentStatus.Confirmed.Name);
            read.IsActive.Should().BeFalse();
            read.AwaitsNewDates.Should().BeTrue();
            read.Session!.Access.Should().BeNull();
        }
    }

    /// <summary>
    /// A session canceled while every day awaits a new date is canceled like any other: the seat
    /// awaits nothing any longer, and no new date can be set that would revive it (ENR-53, #310).
    /// </summary>
    [Fact]
    public async Task CanceledWhileEveryDayAwaitsANewDate_TheSeatAwaitsNothing_AndNoNewDateRevivesIt()
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var days = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(trainingSessionId, days[0].Id);
        await _fixture.PostponeWithoutDateAsync(trainingSessionId, days[1].Id);
        _fixture.Now = days[1].EndsAt.AddDays(2);
        (await _fixture.SendAsync(new CancelTrainingSessionCommand
        {
            TrainingSessionId = trainingSessionId,
            Cause = "VenueUnavailable"
        })).ShouldBeSuccess();

        var result = await _fixture.SendAsync(AWeekLater(trainingSessionId, days[0].Id));
        var detail = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!;
        var page = await _fixture.GetMemberEnrollmentsAsync();

        result.ShouldContainError(TrainingSessionErrorCodes.Canceled);
        foreach (var read in new[] { detail, page.Items.Single() })
        {
            read.IsActive.Should().BeFalse();
            read.AwaitsNewDates.Should().BeFalse();
            read.Session!.Status.Should().Be("Canceled");
            read.Session.Access.Should().BeNull();
        }
    }

    // The first day's hours a week later: a slot that follows both former ones.
    private static RescheduleTrainingOccurrenceCommand AWeekLater(Guid trainingSessionId, Guid occurrenceId) => new()
    {
        TrainingSessionId = trainingSessionId,
        TrainingOccurrenceId = occurrenceId,
        Day = new DateOnly(2027, 3, 22),
        StartsAt = new TimeOnly(9, 0),
        EndsAt = new TimeOnly(12, 0),
        Reason = "Unforeseen"
    };

    /// <summary>
    /// An hour into the former slot of a day postponed without a new date, a withdrawal that loses
    /// the race to another request answers a conflict to read again and stores nothing. Sent again
    /// it gives the seat back on every day, and one more command finds no seat left to give back
    /// (ENR-10, #309).
    /// </summary>
    [Fact]
    public async Task Withdraw_PastAPostponedDay_AfterALostRace_GivesTheSeatBackOnce()
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var postponed = (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId))!.Session!.Occurrences.MinBy(day => day.StartsAt)!;
        _fixture.Now = postponed.StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(trainingSessionId, postponed.Id);
        _fixture.Now = postponed.StartsAt.AddHours(1);
        var withdraw = new WithdrawEnrollmentCommand(enroll.EnrollmentId);

        var lostResult = await _fixture.SendAsync(
            withdraw, saveFails: new ConcurrencyConflictException("The session changed.", new InvalidOperationException()));

        lostResult.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadEnrollmentAsync(enroll.EnrollmentId))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await OnsiteSeatsByDayAsync(trainingSessionId)).Should().Equal(1, 1);

        (await _fixture.SendAsync(withdraw)).ShouldBeSuccess();
        var repeatedResult = await _fixture.SendAsync(withdraw);

        repeatedResult.ShouldContainError(EnrollmentErrorCodes.NotActive);
        (await _fixture.ReadEnrollmentAsync(enroll.EnrollmentId))!.WithdrawnAt.Should().Be(_fixture.Now);
        (await OnsiteSeatsByDayAsync(trainingSessionId)).Should().Equal(0, 0);
    }

    /// <summary>
    /// ENR-108. A withdrawal the reminder worker commits ahead of goes through. Once the participant's
    /// reply was recorded as well, it answers the conflict and the seat stays taken.
    /// </summary>
    /// <param name="replied">Whether a reply was recorded beside the invitation.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Withdraw_PastTheInvitationOfTheWorker_GoesThroughUnlessMoreChanged(bool replied)
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var session = (await _fixture.ReadSessionAsync(trainingSessionId))!;
        _fixture.Now = session.FirstScheduledStart!.Value.AddDays(-3);

        var result = await _fixture.SendAsync(new WithdrawEnrollmentCommand(enroll.EnrollmentId), overtakenBy: async () =>
        {
            await _fixture.InviteToReconfirmAsync();
            if (replied)
            {
                (await _fixture.SendAsync(new ReconfirmEnrollmentCommand(enroll.EnrollmentId, session.FirstScheduleId.Value)))
                    .ShouldBeSuccess();
            }
        });

        var stored = (await _fixture.ReadEnrollmentAsync(enroll.EnrollmentId))!;
        stored.InvitedScheduleId.Should().Be(session.FirstScheduleId);
        if (replied)
        {
            result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
            stored.Status.Should().Be(EnrollmentStatus.Confirmed);
            (await OnsiteSeatsByDayAsync(trainingSessionId)).Should().Equal(1, 1);
        }
        else
        {
            result.ShouldBeSuccess();
            stored.Status.Should().Be(EnrollmentStatus.Withdrawn);
            (await OnsiteSeatsByDayAsync(trainingSessionId)).Should().Equal(0, 0);
        }
    }

    /// <summary>Somebody else's enrollment is neither read, listed nor withdrawn.</summary>
    [Fact]
    public async Task SomebodyElsesEnrollment_IsNotFound()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        _fixture.SignInAsAnotherMember();

        (await _fixture.GetEnrollmentAsync(enroll.EnrollmentId)).Should().BeNull();
        (await _fixture.GetMemberEnrollmentsAsync()).Items.Should().BeEmpty();
        (await _fixture.SendAsync(new WithdrawEnrollmentCommand(enroll.EnrollmentId)))
            .ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// The trainer reads who holds a seat by the names on their accounts; an account without a name
    /// is listed without one, and somebody else's session has no roster.
    /// </summary>
    [Fact]
    public async Task Roster_NamesWhoHoldsASeat_AndOnlyForTheSessionsTrainer()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        _fixture.NameAccount(_fixture.Member, "Grace", "Hopper");
        (await _fixture.SendAsync(new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" }))
            .ShouldBeSuccess();
        _fixture.SignInAsAnotherMember();
        (await _fixture.SendAsync(new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" }))
            .ShouldBeSuccess();

        var roster = await _fixture.GetParticipantsAsync(trainingSessionId);

        roster!.Items.Select(participant => participant.Lastname).Should().BeEquivalentTo(["Hopper", null]);
        _fixture.SignInAsAnotherTrainer();
        (await _fixture.GetParticipantsAsync(trainingSessionId)).Should().BeNull();
    }

    // The seats taken in the room, day by day, as the session stores them.
    private async Task<IEnumerable<int>> OnsiteSeatsByDayAsync(Guid trainingSessionId)
        => (await _fixture.ReadSessionAsync(trainingSessionId))!.Occurrences.Select(day => day.Occupancy.Onsite);

    /// <summary>Only the current revision can be answered. Both participant reads acknowledge it.</summary>
    [Fact]
    public async Task Reconfirm_RefusesStaleSchedulesAndShowsTheReply()
    {
        var session = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = session, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();
        var id = enroll.EnrollmentId;
        var detail = (await _fixture.GetEnrollmentAsync(id))!;
        _fixture.Now = detail.Session!.Occurrences[0].StartsAt.AddDays(-7);
        var revision = (await _fixture.GetMemberEnrollmentsAsync()).Items.Single().ReconfirmationScheduleId!.Value;

        (await _fixture.SendAsync(new ReconfirmEnrollmentCommand(id, Guid.NewGuid()), new InvalidOperationException()))
            .ShouldContainError(EnrollmentErrorCodes.ReconfirmationUnavailable);
        (await _fixture.SendAsync(new ReconfirmEnrollmentCommand(id, revision),
            new ConcurrencyConflictException("Session changed.", new InvalidOperationException())))
            .ShouldContainError(EnrollmentErrorCodes.ReconfirmationOutdated);
        (await _fixture.SendAsync(new ReconfirmEnrollmentCommand(id, revision))).ShouldBeSuccess();
        var roster = (await _fixture.SessionDetailAsync(session))!;
        roster.ReconfirmedCount.Should().Be(1);
        roster.PendingCount.Should().Be(0);
        foreach (var item in new[] { (await _fixture.GetEnrollmentAsync(id))!, (await _fixture.GetMemberEnrollmentsAsync()).Items.Single() })
        {
            item.Status.Should().Be("Confirmed");
            item.Reconfirmed.Should().BeTrue();
            item.ReconfirmationScheduleId.Should().BeNull();
        }
    }
}
