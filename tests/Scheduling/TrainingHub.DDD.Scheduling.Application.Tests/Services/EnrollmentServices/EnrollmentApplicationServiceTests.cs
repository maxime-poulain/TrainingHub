using System.Text.Json;
using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.EnrollmentServices;

/// <summary>
/// The use cases of <see cref="EnrollmentApplicationService"/>, and the roster a trainer reads, each
/// run as a request would run it and judged on what a second session reads back (ADR 0127).
/// </summary>
public sealed class EnrollmentApplicationServiceTests : IAsyncLifetime
{
    private TrainingSessionServiceTestFixture _fixture = null!;

    /// <summary>Declining travel warnings keeps the original seat, and acknowledgment completes the transfer.</summary>
    [Fact]
    public async Task Transfer_ShortTrip_KeepsTheOriginalUntilAcknowledged()
    {
        var (destination, source) = await _fixture.TransferSessionsAsync();
        var (_, afternoon) = await _fixture.ShortTripAsync();
        var original = await EnrolledAsync(source, "Remote");
        (await EnrollAsync(afternoon, "Onsite")).ShouldBeSuccess();
        var offers = await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(original.Session!.TrainingId, new PageRequest()));
        EnrollmentRequest Request(string? key) => new()
        {
            TrainingSessionId = destination,
            Seat = "Onsite",
            TransferFromEnrollmentId = original.Id,
            ReviewedOffer = offers.Items.Single(item => item.Id == destination).OfferRevision,
            TravelAcknowledgment = key
        };

        var warning = (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(Request(null)))).ShouldBeFailure().Single();
        warning.ErrorCode.Should().Be(TrainingSessionErrorCodes.TravelWarning);
        (await _fixture.ReadEnrollmentAsync(original.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await _fixture.ReadSessionAsync(destination))!.Occupancy.Total.Should().Be(0);
        (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(Request(warning.Acknowledgment)))).ShouldBeSuccess();
        (await _fixture.ReadSessionAsync(source))!.Occupancy.Total.Should().Be(0);
        (await _fixture.ReadSessionAsync(destination))!.Occupancy.Total.Should().Be(1);
    }

    /// <summary>AC-ENR-57. A failed commit leaves the original seat intact. A retry swaps access only once.</summary>
    [Fact]
    public async Task Transfer_CommitsBothSeatsOrNeither()
    {
        var (source, destination) = await _fixture.TransferSessionsAsync();
        var original = await EnrolledAsync(source, "Onsite");
        original.CanTransfer.Should().BeTrue();
        var offers = await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(original.Session!.TrainingId, new PageRequest()));
        (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(new EnrollmentRequest
        {
            TrainingSessionId = destination,
            Seat = "Remote",
            TransferFromEnrollmentId = original.Id,
            ReviewedOffer = "stale"
        }), saveFails: new InvalidOperationException())).ShouldContainError(EnrollmentErrorCodes.OfferChanged);
        var request = new EnrollmentRequest
        {
            TrainingSessionId = destination,
            Seat = "Remote",
            TransferFromEnrollmentId = original.Id,
            ReviewedOffer = offers.Items.Single(item => item.Id == destination).OfferRevision
        };
        (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(request),
            saveFails: new ConcurrencyConflictException("Session changed.", new InvalidOperationException())))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadEnrollmentAsync(original.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await _fixture.ReadSessionAsync(source))!.Occupancy.Total.Should().Be(1);
        (await _fixture.ReadSessionAsync(destination))!.Occupancy.Total.Should().Be(0);

        var replacement = (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(request))).ShouldBeSuccess();
        (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(request))).ShouldContainError(EnrollmentErrorCodes.NotActive);

        var before = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(original.Id))).ShouldBeSuccess();
        var after = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(replacement))).ShouldBeSuccess();
        before.Status.Should().Be("Withdrawn");
        before.Session!.Access.Should().BeNull();
        before.OutgoingTransferId.Should().NotBeNull().And.Be(after.IncomingTransferId);
        after.Status.Should().Be("Confirmed");
        after.Session!.Access.Should().NotBeNull();
        after.SeatChanges.Should().BeEmpty();
        (await _fixture.ReadSessionAsync(source))!.Occupancy.Total.Should().Be(0);
        (await _fixture.ReadSessionAsync(destination))!.Occupancy.Total.Should().Be(1);
    }

    /// <summary>Leaving the warning unanswered creates no enrollment or confirmation.</summary>
    [Fact]
    public async Task Enroll_ShortTrip_RequiresAcknowledgment()
    {
        var (morning, afternoon) = await _fixture.ShortTripAsync();
        (await EnrollAsync(morning, "Onsite")).ShouldBeSuccess();
        var warning = (await EnrollAsync(afternoon, "Onsite")).ShouldBeFailure().Single();

        warning.ErrorCode.Should().Be(TrainingSessionErrorCodes.TravelWarning);
        (await _fixture.ReadSessionAsync(afternoon))!.Occupancy.Total.Should().Be(0);
        (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(new EnrollmentRequest
        {
            TrainingSessionId = afternoon,
            Seat = "Onsite",
            TravelAcknowledgment = warning.Acknowledgment
        }))).ShouldBeSuccess();
        (await _fixture.ReadSessionAsync(afternoon))!.Occupancy.Total.Should().Be(1);
    }

    /// <summary>Departure ends access but keeps a participant's own evidence of earlier teaching.</summary>
    [Fact]
    public async Task Leave_KeepsAttendanceEvidenceAndEndsAccess()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        _fixture.NameTraining(session.TrainingId, "Practical DDD");
        var enrollment = await EnrolledAsync(session.Id, "Onsite");
        var first = enrollment.Session!.Occurrences[0];
        _fixture.Now = first.EndsAt;
        (await _fixture.RunAttendanceAsync(service => service.OpenSheetAsync(session.Id, first.Id))).ShouldBeSuccess();
        (await _fixture.RunAttendanceAsync(service => service.RecordMarkAsync(
            session.Id, first.Id, enrollment.Id, new AttendanceMarkRequest { Mark = "Present" }))).ShouldBeSuccess();
        (await _fixture.RunAttendanceAsync(service => service.CloseSheetAsync(session.Id, first.Id))).ShouldBeSuccess();

        (await _fixture.RunAsMemberAsync(service => service.LeaveAsync(enrollment.Id))).ShouldBeSuccess();

        var detail = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollment.Id))).ShouldBeSuccess();
        detail.Status.Should().Be("Left");
        detail.LeftAt.Should().Be(_fixture.Now);
        detail.IsActive.Should().BeFalse();
        detail.CanLeave.Should().BeFalse();
        detail.Session!.Access.Should().BeNull();
        detail.Statement!.Occurrences.Should().ContainSingle();
        detail.Participation.Should().BeEquivalentTo(new { Present = 1, Pending = 0, Absent = 0 });
    }

    /// <summary>AC-ENR-58. One moved class is declined at the start shown, and the enrollment goes on.</summary>
    [Fact]
    public async Task DeclineOccurrence_GivesOneSeatBack_AndBothReadsAgree()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var agreed = enrolled.Session!.Occurrences[0];
        _fixture.Now = _fixture.Now.AddMinutes(1);
        (await _fixture.RunAsync(service => service.RescheduleOccurrenceAsync(session.Id, agreed.Id, AWeekLater()))).ShouldBeSuccess();
        var moved = (await ReadAsync(enrolled.Id)).Session!.Occurrences.Single(day => day.Id == agreed.Id);
        moved.Should().BeEquivalentTo(new { AgreedStart = agreed.StartsAt, AgreedEnd = agreed.EndsAt, CanDecline = true });

        (await DeclineAsync(agreed.StartsAt)).ShouldContainError(EnrollmentErrorCodes.ProposalChanged);
        (await _fixture.RunAsMemberAsync(service => service.DeclineOccurrenceAsync(enrolled.Id, agreed.Id, moved.StartsAt),
            saveFails: new ConcurrencyConflictException("Session changed.", new InvalidOperationException())))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await DeclineAsync(moved.StartsAt)).ShouldBeSuccess();
        (await DeclineAsync(moved.StartsAt)).ShouldContainError(EnrollmentErrorCodes.OccurrenceDeclined);

        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        foreach (var read in new[] { await ReadAsync(enrolled.Id), page.Items.Single() })
        {
            read.Status.Should().Be("Confirmed");
            read.IsActive.Should().BeTrue();
            read.Session!.Occurrences.Single(day => day.Id == agreed.Id).Should().BeEquivalentTo(
                new { DeclinedAt = _fixture.Now, CanDecline = false, AgreedStart = agreed.StartsAt });
            read.Session.Occurrences.Single(day => day.Id != agreed.Id).DeclinedAt.Should().BeNull();
        }

        (await ReadAsync(enrolled.Id)).Participation!.Pending.Should().Be(1, "nobody waits for a class declined");

        var stored = (await _fixture.ReadSessionAsync(session.Id))!;
        stored.Occupancy.Total.Should().Be(1);
        stored.Occurrences.Single(day => day.Id.Value == agreed.Id).Occupancy.Total.Should().Be(0);

        await _fixture.PostponeWithoutDateAsync(session.Id, stored.Occurrences.Single(day => day.Id.Value != agreed.Id).Id.Value);
        (await ReadAsync(enrolled.Id)).WithdrawalRefund.Should().Be(
            new WithdrawalRefundDto(544.50m, moved.StartsAt.AddDays(-7), false), "a class declined is still a class of the session (FIN-27)");
        _fixture.SignInAsAnotherMember();
        (await DeclineAsync(moved.StartsAt)).ShouldContainError(ErrorCodes.NotFound);

        Task<Result> DeclineAsync(DateTimeOffset shown) => _fixture.RunAsMemberAsync(service =>
            service.DeclineOccurrenceAsync(enrolled.Id, agreed.Id, shown));

        async Task<EnrollmentDto> ReadAsync(Guid id) =>
            (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(id))).ShouldBeSuccess();
    }

    /// <summary>Neither a competing change nor a different participant can release the seat.</summary>
    [Fact]
    public async Task Leave_ProtectsTheOwnersSeatUnderAConflict()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollment = await EnrolledAsync(session.Id, "Onsite");
        _fixture.Now = enrollment.Session!.Occurrences[0].StartsAt;
        var lostResult = await _fixture.RunAsMemberAsync(service => service.LeaveAsync(enrollment.Id),
            saveFails: new ConcurrencyConflictException("Session changed.", new InvalidOperationException()));
        lostResult.ShouldContainError(ErrorCodes.ConcurrencyConflict);

        _fixture.SignInAsAnotherMember();
        (await _fixture.RunAsMemberAsync(service => service.LeaveAsync(enrollment.Id),
            saveFails: new InvalidOperationException())).ShouldContainError(ErrorCodes.NotFound);

        (await _fixture.ReadEnrollmentAsync(enrollment.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await _fixture.ReadSessionAsync(session.Id))!.Occupancy.Total.Should().Be(1);
    }

    /// <summary>An undelivered day never counts against the member, even if a mark was taken first.</summary>
    [Fact]
    public async Task ParticipationDistinguishesMissingMarksFromAbsences()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollment = await EnrolledAsync(session.Id, "Onsite");
        var days = enrollment.Session!.Occurrences;
        async Task<ParticipationSummaryDto> ReadAsync() =>
            (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollment.Id))).ShouldBeSuccess().Participation!;

        (await ReadAsync()).Pending.Should().Be(2);
        _fixture.Now = days[0].EndsAt;
        (await ReadAsync()).Should().BeEquivalentTo(new { Unknown = 1, Absent = 0, Pending = 1 });
        (await _fixture.RunAttendanceAsync(service => service.OpenSheetAsync(session.Id, days[0].Id))).ShouldBeSuccess();
        (await _fixture.RunAttendanceAsync(service => service.RecordMarkAsync(
            session.Id, days[0].Id, enrollment.Id, new AttendanceMarkRequest { Mark = "Absent" }))).ShouldBeSuccess();
        (await ReadAsync()).Should().BeEquivalentTo(new { Unknown = 0, Absent = 1, Pending = 1 });
        (await _fixture.RunAttendanceAsync(service => service.DeclareOccurrenceNotGivenAsync(
            session.Id, days[0].Id, new OccurrenceNotGivenRequest { Cause = "VenueUnavailable", Note = "Private" })))
            .ShouldBeSuccess();

        _fixture.Now = days[1].EndsAt;
        (await ReadAsync()).Should().BeEquivalentTo(new { Undelivered = 1, Unknown = 1, Absent = 0, Pending = 0 });
    }

    /// <summary>Even a present mark needs confirmed delivery and unexpired evidence.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StatementsRespectPresumptionAndAttendanceExpiry(bool presumed)
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        _fixture.NameTraining(session.TrainingId, "Practical DDD");
        var enrollment = await EnrolledAsync(session.Id, "Onsite");
        var first = enrollment.Session!.Occurrences.MinBy(day => day.StartsAt)!;
        _fixture.Now = first.EndsAt;
        (await _fixture.RunAttendanceAsync(service => service.OpenSheetAsync(session.Id, first.Id))).ShouldBeSuccess();
        (await _fixture.RunAttendanceAsync(service => service.RecordMarkAsync(
            session.Id, first.Id, enrollment.Id, new AttendanceMarkRequest { Mark = "Present" }))).ShouldBeSuccess();
        if (presumed)
        {
            _fixture.Now = first.EndsAt.AddDays(7);
            await _fixture.PresumeAsync(first.Id);
        }
        else
        {
            (await _fixture.RunAttendanceAsync(service => service.CloseSheetAsync(session.Id, first.Id))).ShouldBeSuccess();
        }

        async Task<AttendanceStatementDto?> ReadAsync() =>
            (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollment.Id))).ShouldBeSuccess().Statement;

        _fixture.Now = first.EndsAt.AddMonths(24).AddTicks(-1);
        ((await ReadAsync()) is not null).Should().Be(!presumed);
        async Task<ParticipationSummaryDto> SummaryAsync() =>
            (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollment.Id))).ShouldBeSuccess().Participation!;

        (await SummaryAsync()).Should().BeEquivalentTo(new { Present = 1, Unknown = 1 });
        _fixture.Now = first.EndsAt.AddMonths(24);
        (await ReadAsync()).Should().BeNull();
        (await SummaryAsync()).Should().BeEquivalentTo(new { Present = 0, Unknown = 2 });
    }

    /// <summary>A mark needs confirmed teaching and the next copy reflects the latest correction.</summary>
    [Fact]
    public async Task StatementReflectsOnlyCurrentAttendance()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var session = await _fixture.APublishedSessionAsync();
        _fixture.NameTraining(session.TrainingId, "Practical DDD");
        var enrollment = await EnrolledAsync(session.Id, "Onsite");
        var day = enrollment.Session!.Occurrences.Single();

        async Task<AttendanceStatementDto?> ReadAsync() =>
            (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollment.Id))).ShouldBeSuccess().Statement;
        async Task MarkAsync(string mark) =>
            (await _fixture.RunAttendanceAsync(service => service.RecordMarkAsync(
                session.Id, day.Id, enrollment.Id, new AttendanceMarkRequest { Mark = mark }))).ShouldBeSuccess();

        _fixture.Now = day.EndsAt;
        (await _fixture.RunAttendanceAsync(service => service.OpenSheetAsync(session.Id, day.Id))).ShouldBeSuccess();
        await MarkAsync("Present");
        (await ReadAsync()).Should().BeNull();
        (await _fixture.RunAttendanceAsync(service => service.CloseSheetAsync(session.Id, day.Id))).ShouldBeSuccess();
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
        (await _fixture.RunAttendanceAsync(service => service.RecordTimeAsync(
            session.Id, day.Id, enrollment.Id, time))).ShouldBeSuccess();
        var timed = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollment.Id))).ShouldBeSuccess();
        timed.Statement!.Revision.Should().NotBe(corrected.Revision);
        timed.Statement.Occurrences.Single().AttendedMinutes.Should().Be(115);
        timed.Participation!.AttendedMinutes.Should().Be(115);
        await MarkAsync("Absent");
        (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollment.Id))).ShouldBeSuccess().Participation!.AttendedMinutes.Should().BeNull();
        (await ReadAsync()).Should().BeNull();
        await MarkAsync("Present");
        (await ReadAsync())!.Revision.Should().NotBe(statement.Revision);
        _fixture.NameAccount(_fixture.Member, "Ada", " ");
        (await ReadAsync()).Should().BeNull();
        _fixture.EraseMemberAccount();
        (await ReadAsync()).Should().BeNull();
    }

    /// <summary>Teaching and attending both occupy the member's time, including remote seats.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Enroll_RefusesConflictingCommitments(bool teaching)
    {
        var firstTrainer = _fixture.Caller;
        var first = await _fixture.APublishedSessionAsync();
        _fixture.SignInAsAnotherTrainer();
        var second = await _fixture.APublishedSessionOverTwoDaysAsync();
        if (teaching)
        {
            _fixture.MemberAsTrainer = firstTrainer;
        }
        else
        {
            (await EnrollAsync(first.Id, "Onsite")).ShouldBeSuccess();
        }

        var result = await EnrollAsync(second.Id, "Remote");

        result.ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        _fixture.SignInAsAnotherMember();
        (await EnrollAsync(second.Id, "Remote")).ShouldBeSuccess();
    }

    /// <summary>The seat remains held but a postponed class no longer reserves the member's time.</summary>
    [Fact]
    public async Task Enroll_IgnoresFormerSlotOfPostponedClass()
    {
        var first = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollment = await EnrolledAsync(first.Id, "Onsite");
        var day = enrollment.Session!.Occurrences.MinBy(item => item.StartsAt)!;
        await _fixture.PostponeWithoutDateAsync(first.Id, day.Id);
        _fixture.SignInAsAnotherTrainer();
        var second = await _fixture.APublishedSessionAsync();

        (await EnrollAsync(second.Id, "Onsite")).ShouldBeSuccess();
        (await _fixture.ReadEnrollmentAsync(enrollment.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed);
    }

    /// <summary>Neither the administrator's saved link nor the trainer's roster can reveal a former member's case.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisciplineReads_StopAtAccountErasureOrEnrollmentExpiry(bool erase)
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        _fixture.Now = enrolled.Session!.Occurrences.Single().StartsAt;
        (await _fixture.RunAsync(service => service.ExcludeEnrollmentAsync(
            session.Id, enrolled.Id, "DeathThreat", "Private explanation"))).ShouldBeSuccess();

        _fixture.ActingForCenter = true;
        var expiry = _fixture.Now.AddMonths(24);
        _fixture.Now = expiry.AddTicks(-1);
        var visible = await _fixture.RunAsMemberAsync(service => service.GetDisciplineCasesAsync(_fixture.Member.Value, new PageRequest()));
        visible.Items.Single().Explanation.Should().Be("Private explanation");
        if (erase)
        {
            _fixture.EraseMemberAccount();
        }
        else
        {
            _fixture.Now = expiry;
        }

        var hidden = await _fixture.RunAsMemberAsync(service => service.GetDisciplineCasesAsync(_fixture.Member.Value, new PageRequest()));
        hidden.Items.Should().BeEmpty();
        hidden.TotalCount.Should().Be(0);
        _fixture.ActingForCenter = false;
        var roster = (await _fixture.RunAsync(service => service.GetParticipantsAsync(session.Id, new PageRequest()))).ShouldBeSuccess();
        if (erase)
        {
            roster.Items.Single().Discipline.Should().BeNull();
        }
        else
        {
            roster.Items.Should().BeEmpty();
        }

        var retained = (await _fixture.ReadEnrollmentAsync(enrolled.Id))!;
        retained.ExclusionMotive!.Explanation.Should().Be("Private explanation");
        retained.AgreedPrice.AmountIncludingVat.Should().Be(544.50m);
    }

    /// <summary>The trainer cannot take the session back to draft after the last withdrawal.</summary>
    [Fact]
    public async Task AfterTheLastWithdrawal_UnpublishDoesNotSave()
    {
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id))).ShouldBeSuccess();

        var result = await _fixture.RunAsync(service => service.UnpublishAsync(session.Id),
            saveFails: new InvalidOperationException());

        result.ShouldContainError(TrainingSessionErrorCodes.EnrollmentHasBegun);
        (await _fixture.ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>The trainer confirms one decision. Only the affected member loses access.</summary>
    [Fact]
    public async Task Exclusion_KeepsTheAgreedPriceAndHidesAccessAtTheFirstStart()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Remote");
        _fixture.Now = enrolled.Session!.Occurrences.Min(day => day.StartsAt);

        var rosterResult = await _fixture.RunAsync(service => service.GetParticipantsAsync(session.Id, new PageRequest()));
        rosterResult.ShouldBeSuccess().Items.Single().Discipline!.ThresholdMet.Should().BeFalse();
        var refusedResult = await _fixture.RunAsync(
            service => service.ExcludeEnrollmentAsync(session.Id, enrolled.Id, "Threats", "Threats against the group"), new InvalidOperationException());
        refusedResult.ShouldContainError(EnrollmentErrorCodes.ReprimandsRequired);
        var exclusionResult = await _fixture.RunAsync(
            service => service.ExcludeEnrollmentAsync(session.Id, enrolled.Id, "DeathThreat", "Explained in person"));
        exclusionResult.ShouldBeSuccess();

        var original = (await _fixture.ReadEnrollmentAsync(enrolled.Id))!;
        original.ExcludedBy.Should().Be(_fixture.CallerAccount);
        original.ExcludedAt.Should().Be(_fixture.Now);
        var detailResult = await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id));
        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        foreach (var item in new[] { detailResult.ShouldBeSuccess(), page.Items.Single() })
        {
            item.Status.Should().Be("Excluded");
            item.ExclusionRefundDue.Should().Be(544.50m);
            item.AgreedPrice.AmountIncludingVat.Should().Be(544.50m);
            item.FullRefundDue.Should().BeNull();
            item.Session!.Access.Should().BeNull();
            item.IsActive.Should().BeFalse();
        }

        var excludedRosterResult = await _fixture.RunAsync(service => service.GetParticipantsAsync(session.Id, new PageRequest()));
        excludedRosterResult.ShouldBeSuccess().Items.Single().Discipline!.RefundDue.Should().Be(544.50m);
        var handoverResult = await _fixture.RunAsync(
            service => service.RecordExclusionDocumentAsync(session.Id, enrolled.Id, "InPerson"));
        handoverResult.ShouldBeSuccess();
        var witnessResult = await _fixture.RunAsync(
            service => service.RecordExclusionDocumentAsync(session.Id, enrolled.Id, "Handwritten"));
        witnessResult.ShouldBeSuccess();
        var signedResult = await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id));
        signedResult.ShouldBeSuccess().CanPayExclusionRefund.Should().BeTrue();
        var deniedResult = await _fixture.RunAsync(service => service.ReinstateEnrollmentAsync(session.Id, enrolled.Id, "Participant identified in error"));
        deniedResult.ShouldContainError(EnrollmentErrorCodes.NotAuthorized);

        _fixture.ActingForCenter = true;
        var cases = await _fixture.RunAsMemberAsync(
            service => service.GetDisciplineCasesAsync(_fixture.Member.Value, new PageRequest()));
        cases.Items.Single().ExcludedAt.Should().Be(_fixture.Now);
        cases.Items.Single().RefundDue.Should().Be(544.50m);
        cases.Items.Single().CanPay.Should().BeTrue();
        var restoreResult = await _fixture.RunAsync(service => service.ReinstateEnrollmentAsync(session.Id, enrolled.Id, "Participant identified in error"));
        restoreResult.ShouldBeSuccess();
        var restored = (await _fixture.ReadEnrollmentAsync(enrolled.Id))!;
        restored.Status.Should().Be(EnrollmentStatus.Confirmed);
        restored.CorrectedExclusions.Single().CorrectedBy.Should().Be(_fixture.Administrator);
        restored.CorrectedExclusions.Single().RequiresReconciliation.Should().BeTrue();
    }

    /// <summary>
    /// Past the former end of a last class that awaits a new date, the roster and the administration's
    /// list both offer the decision, and the trainer's exclusion is stored (ENR-44, ENR-52, #380).
    /// </summary>
    [Fact]
    public async Task Exclusion_PastTheFormerEndOfAPostponedLastClass_IsOfferedOnBothReads_AndAccepted()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(session.Id, days[1].Id);
        _fixture.Now = days[1].EndsAt;

        (await RosterEntryAsync(session.Id)).Discipline.Should().BeEquivalentTo(new { InProgress = true });
        (await DisciplineCaseAsync()).InProgress.Should().BeTrue();
        (await _fixture.RunAsync(service => service.RecordReprimandAsync(
            session.Id, enrolled.Id, "Minor", "Recorded incident"))).ShouldBeSuccess();
        (await _fixture.RunAsync(service => service.ExcludeEnrollmentAsync(
            session.Id, enrolled.Id, "Theft", "Incident witnessed in class"))).ShouldBeSuccess();

        var stored = (await _fixture.ReadEnrollmentAsync(enrolled.Id))!;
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
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(session.Id, days[0].Id);
        _fixture.Now = days[0].EndsAt;

        (await RosterEntryAsync(session.Id)).Discipline.Should().BeNull();
        (await DisciplineCaseAsync()).InProgress.Should().BeFalse();
        (await _fixture.RunAsync(service => service.ExcludeEnrollmentAsync(
                session.Id, enrolled.Id, "Theft", "Incident witnessed in class"), new InvalidOperationException()))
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
        var (sessionId, enrollmentId, days) = await AnEnrollmentFromMondayToFridayAsync();
        await _fixture.PostponeWithoutDateAsync(sessionId, days[1].Id);
        _fixture.Now = days[0].StartsAt.AddDays(2);
        (await _fixture.RunAsync(service => service.ExcludeEnrollmentAsync(
            sessionId, enrollmentId, "Theft", "Incident witnessed in class"))).ShouldBeSuccess();

        ShouldName((await RosterEntryAsync(sessionId)).Discipline!, days[0].StartsAt, _fixture.Now);
        ShouldName(await DisciplineCaseAsync(), days[0].StartsAt, _fixture.Now);
    }

    /// <summary>
    /// ENR-52, ENR-105. The session begins with its first class that has a date: the former slot of a
    /// postponed first class is never given as its start.
    /// </summary>
    [Fact]
    public async Task ExclusionFacts_WithAPostponedFirstClass_StartWithTheNextOne()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var (sessionId, enrollmentId, days) = await AnEnrollmentFromMondayToFridayAsync();
        await _fixture.PostponeWithoutDateAsync(sessionId, days[0].Id);
        _fixture.Now = days[1].StartsAt.AddHours(1);
        (await _fixture.RunAsync(service => service.ExcludeEnrollmentAsync(
            sessionId, enrollmentId, "Theft", "Incident witnessed in class"))).ShouldBeSuccess();

        ShouldName((await RosterEntryAsync(sessionId)).Discipline!, days[1].StartsAt, _fixture.Now);
        ShouldName(await DisciplineCaseAsync(), days[1].StartsAt, _fixture.Now);
    }

    /// <summary>ENR-52, ENR-105. While every class awaits a new date, the session has no start to name.</summary>
    [Fact]
    public async Task ExclusionFacts_WhileEveryClassAwaitsANewDate_NameNoStart()
    {
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        var (sessionId, _, days) = await AnEnrollmentFromMondayToFridayAsync();
        await _fixture.PostponeWithoutDateAsync(sessionId, days[0].Id);
        await _fixture.PostponeWithoutDateAsync(sessionId, days[1].Id);

        ShouldName(await DisciplineCaseAsync(), null, null);
    }

    // Monday 15 and Friday 19 March 2027, read on the Sunday before.
    private async Task<(Guid SessionId, Guid EnrollmentId, EnrollmentOccurrenceDto[] Days)> AnEnrollmentFromMondayToFridayAsync()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync(
            secondDay: TrainingSessionServiceTestFixture.SessionDay.AddDays(4));
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        EnrollmentOccurrenceDto[] days = [.. enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt)];
        _fixture.Now = days[0].StartsAt.AddDays(-1);

        return (session.Id, enrolled.Id, days);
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
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(session.Id, days[0].Id);

        _fixture.Now = days[1].StartsAt;
        (await RosterEntryAsync(session.Id)).CanRefuse.Should().BeFalse();
        (await _fixture.RunAsync(service => service.RefuseEnrollmentAsync(session.Id, enrolled.Id, "ArrivesLate", null),
            new InvalidOperationException())).ShouldContainError(EnrollmentErrorCodes.SessionStarted);

        _fixture.Now = days[1].StartsAt.AddTicks(-1);
        (await RosterEntryAsync(session.Id)).CanRefuse.Should().BeTrue();
        _fixture.Now = days[0].StartsAt;
        (await RosterEntryAsync(session.Id)).CanRefuse.Should().BeTrue();
        (await _fixture.RunAsync(service => service.RefuseEnrollmentAsync(session.Id, enrolled.Id, "ArrivesLate", null)))
            .ShouldBeSuccess();
        (await _fixture.ReadEnrollmentAsync(enrolled.Id))!.Status.Should().Be(EnrollmentStatus.Refused);
    }

    /// <summary>With every class awaiting a new date none has begun, so the refusal stays offered (ENR-53, #386).</summary>
    [Fact]
    public async Task Refusal_WhileEveryClassAwaitsANewDate_IsOffered()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        foreach (var day in days)
        {
            await _fixture.PostponeWithoutDateAsync(session.Id, day.Id);
        }

        _fixture.Now = days[1].EndsAt;

        (await RosterEntryAsync(session.Id)).CanRefuse.Should().BeTrue();
    }

    /// <summary>
    /// A colleague who covers a class reads the roster during it and is never offered a refusal, which
    /// belongs to the session's own trainer, even while the class awaits a teacher (ENR-35, #386).
    /// </summary>
    [Fact]
    public async Task Refusal_IsNeverOfferedToAColleagueWhoCoversAClass()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var first = enrolled.Session!.Occurrences.MinBy(day => day.StartsAt)!;
        _fixture.Now = first.StartsAt.AddDays(-1);
        await _fixture.LeaveCoverUnansweredAsync(session.Id, first.Id, _fixture.SignInAsAnotherTrainer());
        _fixture.Now = first.StartsAt;

        (await RosterEntryAsync(session.Id)).CanRefuse.Should().BeFalse();
        (await _fixture.RunAsync(service => service.RefuseEnrollmentAsync(session.Id, enrolled.Id, "ArrivesLate", null)))
            .ShouldContainError(ErrorCodes.NotFound);
    }

    private async Task<SessionParticipantDto> RosterEntryAsync(Guid trainingSessionId)
        => (await _fixture.RunAsync(service => service.GetParticipantsAsync(trainingSessionId, new PageRequest())))
            .ShouldBeSuccess().Items.Single();

    private async Task<DisciplineCaseDto> DisciplineCaseAsync()
        => (await _fixture.RunAsMemberAsync(service => service.GetDisciplineCasesAsync(_fixture.Member.Value, new PageRequest())))
            .Items.Single();

    /// <summary>A refusal starts retention even if the last occurrence is much later.</summary>
    [Fact]
    public async Task RefusalExpiresOnBothMemberReadsExactlyTwoYearsAfterTheDecision()
    {
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var refusalResult = await _fixture.RunAsync(service =>
            service.RefuseEnrollmentAsync(session.Id, enrolled.Id, "ArrivesLate", null));
        refusalResult.ShouldBeSuccess();

        var deadline = _fixture.Now.AddMonths(24);
        _fixture.Now = deadline.AddTicks(-1);
        var detailResult = await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id));
        detailResult.ShouldBeSuccess().Status.Should().Be("Refused");
        detailResult.ShouldBeSuccess().FullRefundDue.Should().Be(544.50m);

        _fixture.Now = deadline;
        (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldContainError(ErrorCodes.NotFound);
        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        page.TotalCount.Should().Be(0);
    }

    /// <summary>Expired enrollments disappear from all public reads before the cleanup worker runs.</summary>
    [Fact]
    public async Task RetentionHidesMemberHistoryAndRosterAtTheLastEndPlusTwoYears()
    {
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var deadline = enrolled.Session!.Occurrences.Max(day => day.EndsAt).AddMonths(24);
        _fixture.Now = deadline.AddSeconds(-1);
        (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();

        _fixture.Now = deadline;
        (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldContainError(ErrorCodes.NotFound);
        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        page.TotalCount.Should().Be(0);
        var rosterResult = await _fixture.RunAsync(service => service.GetParticipantsAsync(session.Id, new PageRequest()));
        rosterResult.ShouldBeSuccess().TotalCount.Should().Be(0);
        (await _fixture.ReadEnrollmentAsync(enrolled.Id))!.AgreedPrice.AmountIncludingVat.Should().Be(enrolled.AgreedPrice.AmountIncludingVat);
    }

    /// <summary>Both member reads show the full amount owed on a cancellation before the first start.</summary>
    [Fact]
    public async Task BeforeTheFirstStart_CancellationShowsTheRefundOnBothReads()
    {
        var id = await _fixture.ACanceledEnrollmentAsync();

        var detail = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(id))).ShouldBeSuccess();
        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));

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

        var detail = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(id))).ShouldBeSuccess();
        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));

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
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        enrolled.Session!.Access.Should().NotBeNull();
        _fixture.Now = enrolled.Session.Occurrences.Max(day => day.EndsAt);

        var detail = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));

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
    public async Task InitializeAsync() => _fixture = await TrainingSessionServiceTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// A member enrolls in a published session: the enrollment is confirmed at the session's price,
    /// and the session holds the seat.
    /// </summary>
    [Fact]
    public async Task Enroll_InAPublishedSession_ConfirmsAndTakesTheSeat()
    {
        var session = await _fixture.APublishedSessionAsync();

        var enrolled = await EnrolledAsync(session.Id, "Remote");

        enrolled.Status.Should().Be(EnrollmentStatus.Confirmed.Name);
        enrolled.Seat.Should().Be("Remote");
        enrolled.AgreedPrice.AmountExcludingVat.Should().Be(450m);
        enrolled.AgreedPrice.VatRate.Should().Be(21);

        var stored = await _fixture.ReadEnrollmentAsync(enrolled.Id);
        stored!.Participant.Should().Be(_fixture.Member);
        (await _fixture.ReadSessionAsync(session.Id))!.Occupancy.Remote.Should().Be(1);
    }

    /// <summary>A member enrolled already is refused a second seat in the same session.</summary>
    [Fact]
    public async Task Enroll_Twice_IsRefusedAndTakesOneSeat()
    {
        var session = await _fixture.APublishedSessionAsync();
        (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();

        var result = await EnrollAsync(session.Id, "Remote");

        result.ShouldContainError(EnrollmentErrorCodes.AlreadyEnrolled);
        (await _fixture.ReadSessionAsync(session.Id))!.Occupancy.Total.Should().Be(1);
    }

    /// <summary>
    /// Two requests racing past the question are settled by the index: the one that loses hears the
    /// member is already enrolled, not that something went wrong.
    /// </summary>
    [Fact]
    public async Task Enroll_LosingTheRaceToTheIndex_AnswersAlreadyEnrolled()
    {
        var session = await _fixture.APublishedSessionAsync();

        var result = await _fixture.RunAsMemberAsync(
            service => service.EnrollAsync(new EnrollmentRequest { TrainingSessionId = session.Id, Seat = "Onsite" }),
            saveFails: new UniqueConstraintViolationException("IX_Enrollment_OneActivePerParticipant", new InvalidOperationException()));

        result.ShouldContainError(EnrollmentErrorCodes.AlreadyEnrolled);
    }

    /// <summary>
    /// A member's enrollments read the session they are for — its training's title as the Catalog
    /// states it, when, how and where — and the single read answers the same (ADR 0128).
    /// </summary>
    [Fact]
    public async Task MyEnrollments_ReadTheSessionAndItsTrainingsTitle()
    {
        var session = await _fixture.APublishedSessionAsync();
        _fixture.NameTraining(session.TrainingId, "Domain-Driven Design in practice");
        var enrolled = await EnrolledAsync(session.Id, "Onsite");

        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        var read = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();

        foreach (var enrollment in new[] { page.Items.Single(), read, enrolled })
        {
            enrollment.Session.Should().BeEquivalentTo(new
            {
                session.Id,
                session.TrainingId,
                TrainingTitle = "Domain-Driven Design in practice",
                Status = "Published",
                CancellationCause = (string?)null,
                Mode = "Hybrid",
                City = "Brussels"
            });
            enrollment.Session.Occurrences.Should().ContainSingle();
        }
    }

    /// <summary>
    /// An enrollment keeps the title its training carried when the seat was taken: a rename leaves
    /// it and shows beside it as the session's present title, and whoever enrolls after the rename
    /// keeps the new one and reads nobody else's (ENR-49, ADR 0185).
    /// </summary>
    [Fact]
    public async Task MyEnrollments_KeepTheTitleEnrolledUnder_WhenTheTrainingIsRenamed()
    {
        var session = await _fixture.APublishedSessionAsync();
        _fixture.NameTraining(session.TrainingId, "Practical DDD");
        var enrolled = await EnrolledAsync(session.Id, "Onsite");

        _fixture.NameTraining(session.TrainingId, "Advanced DDD");

        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        var read = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        enrolled.AgreedTitle.Should().Be("Practical DDD");
        foreach (var enrollment in new[] { page.Items.Single(), read })
        {
            enrollment.AgreedTitle.Should().Be("Practical DDD");
            enrollment.Session!.TrainingTitle.Should().Be("Advanced DDD");
            enrollment.Session.TrainingIsOnOffer.Should().BeTrue();
        }

        _fixture.SignInAsAnotherMember();
        (await EnrolledAsync(session.Id, "Remote")).AgreedTitle.Should().Be("Advanced DDD");
        (await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest())))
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
        var session = await _fixture.APublishedSessionAsync();
        _fixture.NameTraining(session.TrainingId, "Practical DDD");
        var enrolled = await EnrolledAsync(session.Id, "Onsite");

        _fixture.TakeTrainingOffTheOffer(session.TrainingId);

        var offTheOffer = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        offTheOffer.AgreedTitle.Should().Be("Practical DDD");
        offTheOffer.Session!.TrainingTitle.Should().Be("Practical DDD");
        offTheOffer.Session.TrainingIsOnOffer.Should().BeFalse();

        _fixture.DeleteTraining(session.TrainingId);

        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        var read = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        foreach (var enrollment in new[] { page.Items.Single(), read })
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
        var session = await _fixture.APublishedSessionAsync();
        _fixture.NameTraining(session.TrainingId, "Practical DDD");
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        enrolled.Session!.TrainingIsWithheld.Should().BeFalse("a training on offer is not withheld");

        _fixture.TakeTrainingOffTheOffer(session.TrainingId);

        (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess()
            .Session!.TrainingIsWithheld.Should().BeFalse("its trainer withdrew it, and nobody withheld it");

        _fixture.WithholdTraining(session.TrainingId);

        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        var read = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        foreach (var enrollment in new[] { page.Items.Single(), read })
        {
            enrollment.AgreedTitle.Should().Be("Practical DDD");
            enrollment.Session!.TrainingTitle.Should().Be("Practical DDD");
            enrollment.Session.TrainingIsOnOffer.Should().BeFalse();
            enrollment.Session.TrainingIsWithheld.Should().BeTrue();
        }

        _fixture.ReleaseTraining(session.TrainingId);

        var released = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        released.Session!.TrainingIsWithheld.Should().BeFalse();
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
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        (await _fixture.RunAsync(service => service.RefuseEnrollmentAsync(session.Id, enrolled.Id, "ArrivesLate", null)))
            .ShouldBeSuccess();

        foreach (var enrollment in await BothMemberReadsAsync(enrolled.Id))
        {
            enrollment.Status.Should().Be("Refused");
            enrollment.RefusedByTrainerId.Should().Be(_fixture.Caller.Value);
        }

        _fixture.TakeDownThePageOf(_fixture.Caller);

        foreach (var enrollment in await BothMemberReadsAsync(enrolled.Id))
        {
            enrollment.Status.Should().Be("Refused");
            enrollment.RefusedAt.Should().NotBeNull();
            enrollment.FullRefundDue.Should().Be(544.50m);
            enrollment.RefusedByTrainerId.Should().BeNull("a link to a trainer without a public page leads nowhere");
        }
    }

    // The page of the member's enrollments, which holds this one alone, then the enrollment itself.
    private async Task<EnrollmentDto[]> BothMemberReadsAsync(Guid enrollmentId)
    {
        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        var detailResult = await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollmentId));

        return [page.Items.Single(), detailResult.ShouldBeSuccess()];
    }

    /// <summary>
    /// A training the Catalog does not name is no reason to refuse the seat: the enrollment is taken
    /// and keeps no title (ENR-49).
    /// </summary>
    [Fact]
    public async Task Enroll_InATrainingTheCatalogDoesNotName_TakesTheSeat_AndKeepsNoTitle()
    {
        var session = await _fixture.APublishedSessionAsync();

        var enrolled = await EnrolledAsync(session.Id, "Onsite");

        enrolled.Status.Should().Be(EnrollmentStatus.Confirmed.Name);
        enrolled.AgreedTitle.Should().BeNull();
        enrolled.Session!.TrainingTitle.Should().BeNull();
        (await _fixture.ReadEnrollmentAsync(enrolled.Id))!.AgreedTitle.Should().BeNull();
        (await _fixture.ReadSessionAsync(session.Id))!.Occupancy.Onsite.Should().Be(1);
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
        var session = await _fixture.APublishedSessionAsync();
        var title = new string('d', length);
        _fixture.NameTraining(session.TrainingId, title);

        var enrolled = await EnrolledAsync(session.Id, "Onsite");

        enrolled.Status.Should().Be(EnrollmentStatus.Confirmed.Name);
        enrolled.AgreedTitle.Should().Be(kept ? title : null);
        enrolled.Session!.TrainingTitle.Should().Be(title);
        var stored = (await _fixture.ReadEnrollmentAsync(enrolled.Id))!.AgreedTitle;
        (stored?.Value).Should().Be(kept ? title : null);
    }

    /// <summary>A trainer does not enroll in a session of their own.</summary>
    [Fact]
    public async Task Enroll_InOnesOwnSession_IsRefused()
    {
        var session = await _fixture.APublishedSessionAsync();
        _fixture.MemberAsTrainer = _fixture.Caller;

        var result = await EnrollAsync(session.Id, "Onsite");

        result.ShouldContainError(EnrollmentErrorCodes.OwnSession);
        (await _fixture.ReadSessionAsync(session.Id))!.Occupancy.Total.Should().Be(0);
    }

    /// <summary>A member whose address is not verified is refused.</summary>
    [Fact]
    public async Task Enroll_WithAnUnverifiedAddress_IsRefused()
    {
        var session = await _fixture.APublishedSessionAsync();
        _fixture.LeaveUnverified(_fixture.Member);

        var result = await EnrollAsync(session.Id, "Onsite");

        result.ShouldContainError(EnrollmentErrorCodes.UnverifiedParticipant);
    }

    /// <summary>A draft is not found by a member: it is offered to nobody yet.</summary>
    [Fact]
    public async Task Enroll_InADraft_IsNotFound()
    {
        var draft = await _fixture.AReadyDraftAsync();

        var result = await EnrollAsync(draft.Id, "Onsite");

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>A seat the domain does not know is refused before any session is read.</summary>
    [Fact]
    public async Task Enroll_InAnUnknownSeat_IsRefused()
    {
        var session = await _fixture.APublishedSessionAsync();

        var result = await EnrollAsync(session.Id, "Balcony");

        result.ShouldContainError(TrainingSessionErrorCodes.UnknownSeat);
    }

    /// <summary>
    /// A member withdraws before the session begins: the enrollment is withdrawn, kept, and the seat
    /// is free again.
    /// </summary>
    [Fact]
    public async Task Withdraw_BeforeTheSessionBegins_GivesTheSeatBack()
    {
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");

        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id))).ShouldBeSuccess();

        var stored = await _fixture.ReadEnrollmentAsync(enrolled.Id);
        stored!.Status.Should().Be(EnrollmentStatus.Withdrawn);
        stored.WithdrawnAt.Should().Be(Moments.Now);
        (await _fixture.ReadSessionAsync(session.Id))!.Occupancy.Total.Should().Be(0);
    }

    /// <summary>
    /// FIN-26, FIN-27, FIN-29. Both reads announce the refund until the deadline, that instant included. A member
    /// who still counts on it afterward is refused and keeps their seat, and one who does not withdraws without it.
    /// </summary>
    /// <param name="ticksFromTheDeadline">When the member withdraws, counted from the refund deadline.</param>
    /// <param name="refunded">Whether the withdrawal is refunded.</param>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task Withdraw_AroundTheRefundDeadline_GivesWhatBothReadsAnnounced(long ticksFromTheDeadline, bool refunded)
    {
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var deadline = enrolled.Session!.Occurrences.Single().StartsAt.AddDays(-7);
        _fixture.Now = deadline.AddTicks(ticksFromTheDeadline);

        foreach (var read in await ReadBothWaysAsync())
        {
            read.WithdrawalRefund.Should().Be(new WithdrawalRefundDto(refunded ? 544.50m : null, deadline, false));
            read.FullRefundDue.Should().BeNull("nothing is owed before the withdrawal");
        }

        var expectingARefundResult = await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id, refundExpected: true));
        if (!refunded)
        {
            expectingARefundResult.ShouldContainError(EnrollmentErrorCodes.RefundNoLongerDue);
            (await _fixture.ReadEnrollmentAsync(enrolled.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed);
            (await _fixture.ReadSessionAsync(session.Id))!.Occupancy.Total.Should().Be(1);
            (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id))).ShouldBeSuccess();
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
        [
            (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess(),
            (await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()))).Items.Single()
        ];
    }

    /// <summary>
    /// FIN-29. A member who changes session counting on a refund that is no longer kept is refused, and neither
    /// session changes. Told of none, they change session.
    /// </summary>
    [Fact]
    public async Task Transfer_CountingOnARefundNoLongerDue_ChangesNeitherSession()
    {
        var (source, destination) = await _fixture.TransferSessionsAsync(refundEndsFirst: true);
        var original = await EnrolledAsync(source, "Onsite");
        _fixture.Now = original.WithdrawalRefund!.Deadline!.Value.AddTicks(1);
        var offers = await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(original.Session!.TrainingId, new PageRequest()));
        EnrollmentRequest Request(bool refundExpected) => new()
        {
            TrainingSessionId = destination,
            Seat = "Remote",
            TransferFromEnrollmentId = original.Id,
            ReviewedOffer = offers.Items.Single(item => item.Id == destination).OfferRevision,
            RefundExpected = refundExpected
        };

        (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(Request(refundExpected: true))))
            .ShouldContainError(EnrollmentErrorCodes.RefundNoLongerDue);

        (await _fixture.ReadEnrollmentAsync(original.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await _fixture.ReadSessionAsync(source))!.Occupancy.Total.Should().Be(1);
        (await _fixture.ReadSessionAsync(destination))!.Occupancy.Total.Should().Be(0);
        var held = (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(Request(refundExpected: false)))).ShouldBeSuccess();
        (await _fixture.ReadEnrollmentAsync(held))!.RefundLostByTransfer.Should().BeTrue();
    }

    /// <summary>FIN-28. After a transfer made too late the member reads why nothing is refunded, and withdraws without it.</summary>
    [Fact]
    public async Task Withdraw_AfterATransferMadeTooLate_RefundsNothing()
    {
        var (left, held) = await _fixture.TransferredTooLateAsync();

        var before = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(held))).ShouldBeSuccess();
        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(held, refundExpected: true)))
            .ShouldContainError(EnrollmentErrorCodes.RefundNoLongerDue);
        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(held))).ShouldBeSuccess();
        var history = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));

        before.WithdrawalRefund.Should().Be(new WithdrawalRefundDto(null, null, true));
        history.Items.Select(item => item.Id).Should().BeEquivalentTo([left, held]);
        history.Items.Should().OnlyContain(item => item.Status == "Withdrawn" && item.FullRefundDue == null);
    }

    /// <summary>FIN-27. With no date left to count from, both reads announce the refund without a deadline.</summary>
    [Fact]
    public async Task Withdraw_WhileEveryDayAwaitsANewDate_IsRefunded()
    {
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var day = enrolled.Session!.Occurrences.Single();
        _fixture.Now = day.StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(session.Id, day.Id);

        var before = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id, refundExpected: true))).ShouldBeSuccess();
        var after = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();

        before.WithdrawalRefund.Should().Be(new WithdrawalRefundDto(544.50m, null, false));
        after.FullRefundDue.Should().Be(544.50m);
    }

    /// <summary>A withdrawn member enrolls again in a new enrollment, the first one kept.</summary>
    [Fact]
    public async Task Enroll_AfterWithdrawing_StartsANewEnrollment()
    {
        var session = await _fixture.APublishedSessionAsync();
        var first = await EnrolledAsync(session.Id, "Onsite");
        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(first.Id))).ShouldBeSuccess();

        var second = await EnrolledAsync(session.Id, "Remote");

        second.Id.Should().NotBe(first.Id);
        (await _fixture.ReadEnrollmentAsync(first.Id))!.Status.Should().Be(EnrollmentStatus.Withdrawn);
        (await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest())))
            .TotalCount.Should().Be(2);
    }

    /// <summary>Once the first occurrence has started, the seat is kept.</summary>
    [Fact]
    public async Task Withdraw_OnceTheSessionHasBegun_IsRefused()
    {
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        _fixture.Now = new DateTimeOffset(TrainingSessionServiceTestFixture.SessionDay, new TimeOnly(10, 0), TimeSpan.Zero);

        var result = await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id));

        result.ShouldContainError(EnrollmentErrorCodes.SessionStarted);
        (await _fixture.ReadEnrollmentAsync(enrolled.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed);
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
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(session.Id, days[0].Id);
        _fixture.Now = days[1].StartsAt.AddSeconds(-secondsBeforeTheNextStart);

        var detail = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        var result = await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id));

        foreach (var read in new[] { detail, page.Items.Single() })
        {
            read.IsActive.Should().BeTrue();
            read.Session!.Occurrences.OrderBy(day => day.StartsAt).Select(day => day.Postponed).Should().Equal(true, false);
        }

        var stored = (await _fixture.ReadEnrollmentAsync(enrolled.Id))!;
        var seatsTaken = await OnsiteSeatsByDayAsync(session.Id);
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
    /// former slot to long after the last former end, both reads say the seat is held and awaits new
    /// dates, never that the enrollment is active or its session over, and give no way in. Nothing
    /// has begun, so the seat can still be given back, on every day (ENR-52, ENR-10, #310).
    /// </summary>
    /// <param name="hoursFromTheLastFormerEnd">When the member reads, counted from the last former end.</param>
    [Theory]
    [InlineData(-26)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(24 * 30)]
    public async Task EveryDayPostponed_HoldsTheSeatWithoutAccess_AndLeavesWithdrawalOpen(int hoursFromTheLastFormerEnd)
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(session.Id, days[0].Id);
        await _fixture.PostponeWithoutDateAsync(session.Id, days[1].Id);
        _fixture.Now = days[1].EndsAt.AddHours(hoursFromTheLastFormerEnd);

        var detail = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));

        foreach (var read in new[] { detail, page.Items.Single() })
        {
            read.Status.Should().Be(EnrollmentStatus.Confirmed.Name);
            read.IsActive.Should().BeFalse();
            read.AwaitsNewDates.Should().BeTrue();
            read.Session!.Status.Should().Be("Published");
            read.Session.Access.Should().BeNull();
            read.Session.Occurrences.Select(day => day.Postponed).Should().Equal(true, true);
        }

        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id))).ShouldBeSuccess();

        var stored = (await _fixture.ReadEnrollmentAsync(enrolled.Id))!;
        stored.Status.Should().Be(EnrollmentStatus.Withdrawn);
        stored.WithdrawnAt.Should().Be(_fixture.Now);
        (await OnsiteSeatsByDayAsync(session.Id)).Should().Equal(0, 0);
        var afterwards = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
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
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        var (postponed, kept) = postponeTheFirstDay ? (days[0], days[1]) : (days[1], days[0]);
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(session.Id, postponed.Id);

        _fixture.Now = kept.EndsAt.AddTicks(-1);
        var before = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        var pageBefore = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        _fixture.Now = kept.EndsAt;
        var after = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        var pageAfter = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        var result = await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id));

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
        (await _fixture.ReadEnrollmentAsync(enrolled.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await OnsiteSeatsByDayAsync(session.Id)).Should().Equal(1, 1);
    }

    /// <summary>
    /// A new date makes a postponed day an appointment again: the enrollment is active until that
    /// day ends, with the way in for the seat held on it, while the other day still awaits its own
    /// date and takes the seat back to waiting once the dated one is over (ENR-54, #310).
    /// </summary>
    [Fact]
    public async Task OnceADayHasItsNewDate_TheEnrollmentIsActiveAgain_WhileTheOtherDayStillAwaitsItsOwn()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(session.Id, days[0].Id);
        await _fixture.PostponeWithoutDateAsync(session.Id, days[1].Id);
        _fixture.Now = days[1].EndsAt.AddDays(2);

        (await _fixture.RunAsync(service => service.RescheduleOccurrenceAsync(session.Id, days[0].Id, AWeekLater()))).ShouldBeSuccess();

        var active = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        var pageActive = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        _fixture.Now = days[0].EndsAt.AddDays(7);
        var waiting = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        var pageWaiting = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));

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
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var days = enrolled.Session!.Occurrences.OrderBy(day => day.StartsAt).ToArray();
        _fixture.Now = days[0].StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(session.Id, days[0].Id);
        await _fixture.PostponeWithoutDateAsync(session.Id, days[1].Id);
        _fixture.Now = days[1].EndsAt.AddDays(2);
        (await _fixture.RunAsync(service => service.CancelAsync(
            session.Id, new TrainingSessionCancellationRequest { Cause = "VenueUnavailable" }))).ShouldBeSuccess();

        var result = await _fixture.RunAsync(service => service.RescheduleOccurrenceAsync(session.Id, days[0].Id, AWeekLater()));
        var detail = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id))).ShouldBeSuccess();
        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));

        result.ShouldContainError(TrainingSessionErrorCodes.Canceled);
        foreach (var read in new[] { detail, page.Items.Single() })
        {
            read.IsActive.Should().BeFalse();
            read.AwaitsNewDates.Should().BeFalse();
            read.Session!.Status.Should().Be("Canceled");
            read.Session.Access.Should().BeNull();
        }
    }

    /// <summary>An enrollment withdrawn already answers that it holds no seat.</summary>
    [Fact]
    public async Task Withdraw_Twice_IsRefused()
    {
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id))).ShouldBeSuccess();

        var result = await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id));

        result.ShouldContainError(EnrollmentErrorCodes.NotActive);
    }

    /// <summary>
    /// An hour into the former slot of a day postponed without a new date, a withdrawal that loses
    /// the race to another request answers a conflict to read again and stores nothing. Asked again
    /// it gives the seat back on every day, and one more request finds no seat left to give back
    /// (ENR-10, #309).
    /// </summary>
    [Fact]
    public async Task Withdraw_PastAPostponedDay_AfterALostRace_GivesTheSeatBackOnce()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        var postponed = enrolled.Session!.Occurrences.MinBy(day => day.StartsAt)!;
        _fixture.Now = postponed.StartsAt.AddDays(-1);
        await _fixture.PostponeWithoutDateAsync(session.Id, postponed.Id);
        _fixture.Now = postponed.StartsAt.AddHours(1);

        var lostResult = await _fixture.RunAsMemberAsync(
            service => service.WithdrawAsync(enrolled.Id),
            saveFails: new ConcurrencyConflictException("The session changed.", new InvalidOperationException()));

        lostResult.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadEnrollmentAsync(enrolled.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await OnsiteSeatsByDayAsync(session.Id)).Should().Equal(1, 1);

        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id))).ShouldBeSuccess();
        var repeatedResult = await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id));

        repeatedResult.ShouldContainError(EnrollmentErrorCodes.NotActive);
        (await _fixture.ReadEnrollmentAsync(enrolled.Id))!.WithdrawnAt.Should().Be(_fixture.Now);
        (await OnsiteSeatsByDayAsync(session.Id)).Should().Equal(0, 0);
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
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        _fixture.Now = enrolled.Session!.Occurrences.Min(day => day.StartsAt).AddDays(-3);
        var revision = (await _fixture.ReadSessionAsync(session.Id))!.FirstScheduleId.Value;

        var result = await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id), overtakenBy: async () =>
        {
            await _fixture.InviteToReconfirmAsync();
            if (replied)
            {
                (await _fixture.RunAsMemberAsync(service => service.ReconfirmAsync(enrolled.Id, revision))).ShouldBeSuccess();
            }
        });

        var stored = (await _fixture.ReadEnrollmentAsync(enrolled.Id))!;
        stored.InvitedScheduleId!.Value.Should().Be(revision);
        if (replied)
        {
            result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
            stored.Status.Should().Be(EnrollmentStatus.Confirmed);
            (await OnsiteSeatsByDayAsync(session.Id)).Should().Equal(1, 1);
        }
        else
        {
            result.ShouldBeSuccess();
            stored.Status.Should().Be(EnrollmentStatus.Withdrawn);
            (await OnsiteSeatsByDayAsync(session.Id)).Should().Equal(0, 0);
        }
    }

    /// <summary>Somebody else's enrollment is neither read nor withdrawn: it is not found.</summary>
    [Fact]
    public async Task SomebodyElsesEnrollment_IsNotFound()
    {
        var session = await _fixture.APublishedSessionAsync();
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        _fixture.SignInAsAnotherMember();

        (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrolled.Id)))
            .ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(enrolled.Id)))
            .ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadSessionAsync(session.Id))!.Occupancy.Total.Should().Be(1);
    }

    /// <summary>
    /// The trainer reads who holds a seat, by the names on their accounts; a
    /// withdrawal leaves the roster.
    /// </summary>
    [Fact]
    public async Task Roster_ListsWhoHoldsASeat_ByName()
    {
        var session = await _fixture.APublishedSessionAsync();
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        (await EnrollAsync(session.Id, "Onsite")).ShouldBeSuccess();
        _fixture.SignInAsAnotherMember();
        var left = await EnrolledAsync(session.Id, "Remote");
        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(left.Id))).ShouldBeSuccess();

        var roster = (await _fixture.RunAsync(service => service.GetParticipantsAsync(session.Id, new PageRequest()))).ShouldBeSuccess();

        roster.Items.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Firstname = "Ada",
            Lastname = "Lovelace",
            Seat = "Onsite"
        });
    }

    /// <summary>Somebody else's session has no roster to read.</summary>
    [Fact]
    public async Task Roster_OfSomebodyElsesSession_IsNotFound()
    {
        var session = await _fixture.APublishedSessionAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.RunAsync(service => service.GetParticipantsAsync(session.Id, new PageRequest()));

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    private Task<Shared.Common.Results.Result<Guid>> EnrollAsync(Guid trainingSessionId, string seat)
        => _fixture.RunAsMemberAsync(service => service.EnrollAsync(
            new EnrollmentRequest { TrainingSessionId = trainingSessionId, Seat = seat }));

    // Enrolls, then reads the enrollment back by the identifier the enrollment answered: a creation
    // answers the identity of what it created and nothing more (ADR 0129).
    private async Task<EnrollmentDto> EnrolledAsync(Guid trainingSessionId, string seat)
    {
        var enrollmentId = (await EnrollAsync(trainingSessionId, seat)).ShouldBeSuccess();

        return (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollmentId))).ShouldBeSuccess();
    }

    // The first day's hours a week later: a slot that follows both former ones.
    private static TrainingOccurrenceRescheduleRequest AWeekLater() => new()
    {
        Day = TrainingSessionServiceTestFixture.SessionDay.AddDays(7),
        StartsAt = new TimeOnly(9, 0),
        EndsAt = new TimeOnly(12, 0),
        Reason = "Unforeseen"
    };

    // The seats taken in the room, day by day, as the session stores them.
    private async Task<IEnumerable<int>> OnsiteSeatsByDayAsync(Guid trainingSessionId)
        => (await _fixture.ReadSessionAsync(trainingSessionId))!.Occurrences.Select(day => day.Occupancy.Onsite);

    /// <summary>Only the current participant can reply. Their seat stays occupied.</summary>
    [Fact]
    public async Task Reconfirm_CountsOnlyCurrentRepliesAndKeepsTheSeat()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var enrollment = await EnrolledAsync(session.Id, "Onsite");
        _fixture.Now = enrollment.Session!.Occurrences[0].StartsAt.AddDays(-7);
        var open = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollment.Id))).ShouldBeSuccess();
        var revision = open.ReconfirmationScheduleId!.Value;
        (await _fixture.RunAsMemberAsync(service => service.ReconfirmAsync(enrollment.Id, Guid.NewGuid()),
            saveFails: new InvalidOperationException())).ShouldContainError(EnrollmentErrorCodes.ReconfirmationUnavailable);
        (await _fixture.RunAsMemberAsync(service => service.ReconfirmAsync(enrollment.Id, revision),
            saveFails: new ConcurrencyConflictException("Session changed.", new InvalidOperationException())))
            .ShouldContainError(EnrollmentErrorCodes.ReconfirmationOutdated);
        (await _fixture.ReadBackAsync(session.Id)).PendingCount.Should().Be(1);

        (await _fixture.RunAsMemberAsync(service => service.ReconfirmAsync(enrollment.Id, revision))).ShouldBeSuccess();
        (await _fixture.RunAsMemberAsync(service => service.ReconfirmAsync(enrollment.Id, revision),
            saveFails: new InvalidOperationException())).ShouldBeSuccess();
        _fixture.SignInAsAnotherMember();
        (await _fixture.RunAsMemberAsync(service => service.ReconfirmAsync(enrollment.Id, revision),
            saveFails: new InvalidOperationException())).ShouldContainError(ErrorCodes.NotFound);

        var detail = await _fixture.ReadBackAsync(session.Id);
        detail.ReconfirmedCount.Should().Be(1);
        detail.PendingCount.Should().Be(0);
        detail.OnsiteSeatsTaken.Should().Be(1);
    }
}
