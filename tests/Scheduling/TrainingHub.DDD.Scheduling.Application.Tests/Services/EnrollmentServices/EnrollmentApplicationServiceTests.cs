using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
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
    /// The page and the single read preserve the title offered when the participant enrolled.
    /// </summary>
    [Fact]
    public async Task MyEnrollments_ReadTheSessionAndItsTrainingsTitle()
    {
        var session = await _fixture.APublishedSessionAsync();
        _fixture.NameTraining(session.TrainingId, "Domain-Driven Design in practice");
        var enrolled = await EnrolledAsync(session.Id, "Onsite");
        _fixture.NameTraining(session.TrainingId, "Renamed after enrollment");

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

    /// <summary>A withdrawn member enrolls again in a new enrollment, the first one kept.</summary>
    [Fact]
    public async Task Enroll_AfterWithdrawing_StartsANewEnrollment()
    {
        var session = await _fixture.APublishedSessionAsync();
        var first = await EnrolledAsync(session.Id, "Onsite");
        (await _fixture.RunAsMemberAsync(service => service.WithdrawAsync(first.Id))).ShouldBeSuccess();

        _fixture.NameTraining(session.TrainingId, "Advanced DDD");
        var second = await EnrolledAsync(session.Id, "Remote");

        second.Id.Should().NotBe(first.Id);
        (await _fixture.ReadEnrollmentAsync(first.Id))!.Status.Should().Be(EnrollmentStatus.Withdrawn);
        var page = await _fixture.RunAsMemberAsync(service => service.GetByCurrentParticipantAsync(new PageRequest()));
        page.TotalCount.Should().Be(2);
        page.Items.Single(item => item.Id == first.Id).Session!.TrainingTitle.Should().Be("Practical DDD");
        page.Items.Single(item => item.Id == second.Id).Session!.TrainingTitle.Should().Be("Advanced DDD");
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
}
