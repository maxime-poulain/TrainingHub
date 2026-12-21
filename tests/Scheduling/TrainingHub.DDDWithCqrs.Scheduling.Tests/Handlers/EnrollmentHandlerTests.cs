using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ExcludeEnrollment;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ReinstateEnrollment;
using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Close;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Open;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordMark;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Withdraw;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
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
        await MarkAsync("Absent");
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
}
