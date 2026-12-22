using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>Exclusion ends a single enrollment after the first start (ENR-44).</summary>
public sealed class EnrollmentExclusionTests
{
    private static readonly ExclusionMotive Theft = ExclusionMotive.Create("Theft", "Explained at the meeting").ShouldBeSuccess();

    /// <summary>The first start is inclusive. The last end is exclusive even with a sheet still open.</summary>
    [Fact]
    public async Task Exclude_OnlyDuringTheSession_Once()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var first = session.Occurrences.Min(day => day.FirstStart);
        var end = session.Occurrences.Max(day => day.Schedule.EndsAt);
        var author = UserId.Generate();
        EnrollmentDomainService.Exclude(session, enrollment, author, session.TrainerId, false, Theft, first.AddTicks(-1))
            .ShouldContainError(EnrollmentErrorCodes.SessionNotStarted);
        EnrollmentDomainService.Exclude(session, enrollment, author, session.TrainerId, false, Theft, end)
            .ShouldContainError(TrainingSessionErrorCodes.AlreadyOver);
        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        enrollment.ExcludedAt.Should().BeNull();
        enrollment.ExcludedBy.Should().BeNull();
        enrollment.ExclusionMotive.Should().BeNull();

        EnrollmentDomainService.Exclude(session, enrollment, author, session.TrainerId, false, Theft, first).ShouldBeSuccess();
        EnrollmentDomainService.Exclude(session, enrollment, UserId.Generate(), null, true, Theft, end.AddTicks(-1))
            .ShouldContainError(EnrollmentErrorCodes.NotActive);

        enrollment.ExcludedAt.Should().Be(first);
        enrollment.ExcludedBy.Should().Be(author);
        enrollment.ExclusionMotive.Should().Be(Theft);
        enrollment.AgreedPrice.Should().Be(Prices.Standard);
        enrollment.Status.IsActiveAt(session.Status, end, first).Should().BeFalse();
        enrollment.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<EnrollmentEndedDomainEvent>();
    }

    /// <summary>
    /// A last class that awaits a new date keeps the session open: a reprimand, then an exclusion, are
    /// accepted at its former end and after it, by the trainer and by the administration.
    /// </summary>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 24)]
    [InlineData(true, 24)]
    public async Task ReprimandAndExclude_PastTheFormerEndOfAPostponedLastClass_AreAccepted(bool forCenter, int hoursAfter)
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var last = LastClassOf(session);
        var now = last.Schedule.EndsAt.AddHours(hoursAfter);
        Postpone(session, calendar, last);
        var author = UserId.Generate();
        var trainer = forCenter ? null : session.TrainerId;

        EnrollmentDomainService.RecordReprimand(session, enrollment, author, trainer, forCenter,
            ReprimandSeverity.Minor, now, Justifications.Of("Recorded incident")).ShouldBeSuccess();
        EnrollmentDomainService.Exclude(session, enrollment, author, trainer, forCenter, Theft, now).ShouldBeSuccess();

        enrollment.Reprimands.Should().ContainSingle();
        enrollment.Status.Should().Be(EnrollmentStatus.Excluded);
        enrollment.ExcludedAt.Should().Be(now);
    }

    /// <summary>Once the postponed class has a new date, its new end closes the session to these decisions.</summary>
    [Fact]
    public async Task Exclude_OnceThePostponedLastClassHasANewDate_IsAcceptedUntilItsNewEnd()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var last = LastClassOf(session);
        Postpone(session, calendar, last);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, last.Id, Moments.ScheduleIn(40),
            RescheduleReason.Unforeseen, UserId.Generate(), last.Schedule.StartsAt).ShouldBeSuccess();
        var end = Moments.ScheduleIn(40).EndsAt;

        EnrollmentDomainService.Exclude(session, enrollment, UserId.Generate(), session.TrainerId, false, Theft, end)
            .ShouldContainError(TrainingSessionErrorCodes.AlreadyOver);
        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        EnrollmentDomainService.Exclude(session, enrollment, UserId.Generate(), session.TrainerId, false, Theft, end.AddTicks(-1))
            .ShouldBeSuccess();
    }

    /// <summary>A class that awaits a new date does not begin the session: nobody is reprimanded or excluded before a class is given.</summary>
    [Fact]
    public async Task ReprimandAndExclude_WhileNoClassHasBegun_AreRefused_WhateverFormerSlotWentBy()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var first = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        Postpone(session, calendar, first);
        var now = first.Schedule.EndsAt;

        EnrollmentDomainService.Exclude(session, enrollment, UserId.Generate(), session.TrainerId, false, Theft, now)
            .ShouldContainError(EnrollmentErrorCodes.SessionNotStarted);
        EnrollmentDomainService.RecordReprimand(session, enrollment, UserId.Generate(), session.TrainerId, false,
            ReprimandSeverity.Minor, now, Justifications.Of("Recorded incident")).ShouldContainError(EnrollmentErrorCodes.SessionNotStarted);

        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        enrollment.Reprimands.Should().BeEmpty();
        enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>The postponement extends nobody's cover: a substitute keeps the window of the classes they accepted.</summary>
    [Fact]
    public async Task Exclude_ByASubstitute_StillEndsWithTheClassesTheyAccepted()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var substitute = TrainerCalendar.OpenFor(TrainerId.Generate());
        var first = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        var last = LastClassOf(session);
        TrainingSessionPlanningDomainService.ProposeReplacement(session, substitute, UserId.Generate(), [first.Id], Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, substitute, session.Replacements.Single().Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [calendar.Id] = calendar }, Moments.Now, UserId.Generate()).ShouldBeSuccess();
        Postpone(session, calendar, last);
        var now = last.Schedule.EndsAt;

        EnrollmentDomainService.Exclude(session, enrollment, UserId.Generate(), substitute.Id, false, Theft, now)
            .ShouldContainError(EnrollmentErrorCodes.NotAuthorized);
        EnrollmentDomainService.Exclude(session, enrollment, UserId.Generate(), session.TrainerId, false, Theft, now)
            .ShouldBeSuccess();
    }

    /// <summary>No caller can cross the enrollment boundary, including an administrator acting on themselves.</summary>
    [Fact]
    public async Task Exclude_RejectsUnrelatedSessionsTrainersAndParticipants()
    {
        var (session, _) = Sessions.Published();
        var (other, _) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        var now = session.Occurrences.Single().FirstStart;

        EnrollmentDomainService.Exclude(other, enrollment, UserId.Generate(), other.TrainerId, false, Theft, now)
            .ShouldContainError(EnrollmentErrorCodes.NotAuthorized);
        EnrollmentDomainService.Exclude(session, enrollment, UserId.Generate(), other.TrainerId, false, Theft, now)
            .ShouldContainError(EnrollmentErrorCodes.NotAuthorized);
        EnrollmentDomainService.Exclude(session, enrollment, enrollment.Participant, null, true, Theft, now)
            .ShouldContainError(EnrollmentErrorCodes.NotAuthorized);
        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>The incident at the threshold qualifies. Reprimands alone never exclude anyone.</summary>
    [Theory]
    [InlineData("Minor", 3)]
    [InlineData("Serious", 2)]
    public async Task Reprimands_PermitAnExplicitDecisionAtTheThreshold(string grade, int required)
    {
        var (session, _) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        var now = session.Occurrences.Single().FirstStart;
        var author = UserId.Generate();
        var severity = ReprimandSeverity.Create(grade).ShouldBeSuccess();
        var motive = ExclusionMotive.Create("Threats", "The justified decision").ShouldBeSuccess();
        for (var index = 0; index < required; index++)
        {
            now = now.AddMinutes(1);
            EnrollmentDomainService.Exclude(session, enrollment, author, session.TrainerId, false, motive, now)
                .ShouldContainError(EnrollmentErrorCodes.ReprimandsRequired);
            EnrollmentDomainService.RecordReprimand(session, enrollment, author, session.TrainerId, false, severity, now, Justifications.Of("Recorded incident"))
                .ShouldBeSuccess();
        }

        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        enrollment.Reprimands.Should().HaveCount(required);
        EnrollmentDomainService.Exclude(session, enrollment, author, session.TrainerId, false, motive, now)
            .ShouldBeSuccess();
        enrollment.Status.Should().Be(EnrollmentStatus.Excluded);
    }

    /// <summary>A generic threat or violent behavior does not automatically establish an immediate offense.</summary>
    [Fact]
    public void ExclusionMotive_RequiresAnExplicitGround()
    {
        ExclusionMotive.Create("Threats", "The justified decision").ShouldBeSuccess().PermitsImmediateExclusion.Should().BeFalse();
        ExclusionMotive.Create("ViolentBehavior", "The justified decision").ShouldBeSuccess().PermitsImmediateExclusion.Should().BeFalse();
        ExclusionMotive.Create("Unknown", "The justified decision").ShouldContainError(EnrollmentErrorCodes.InvalidMotive);
        ConductMotive.Create("Theft", null).ShouldContainError(EnrollmentErrorCodes.InvalidMotive);
        ReprimandSeverity.Create("Unknown").ShouldContainError(EnrollmentErrorCodes.InvalidReprimandSeverity);
    }

    /// <summary>Administration can act between occurrences and alone can correct an erroneous decision.</summary>
    [Theory]
    [InlineData("PhysicalAssault")]
    [InlineData("DeathThreat")]
    [InlineData("Harassment")]
    [InlineData("Theft")]
    public async Task ImmediateOffense_AllowsExclusionWithoutReprimandsAndPreservesTheCorrection(string code)
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var now = session.Occurrences.Min(day => day.Schedule.EndsAt).AddHours(1);
        var author = UserId.Generate();
        var administrator = UserId.Generate();
        var motive = ExclusionMotive.Create(code, "The justified decision").ShouldBeSuccess();

        EnrollmentDomainService.Exclude(session, enrollment, author, null, true, motive, now).ShouldBeSuccess();
        EnrollmentDomainService.Reinstate(session, enrollment, author, false, now, Justifications.Of("Wrong participant"))
            .ShouldContainError(EnrollmentErrorCodes.NotAuthorized);
        enrollment.Status.Should().Be(EnrollmentStatus.Excluded);
        EnrollmentDomainService.Reinstate(session, enrollment, administrator, true, now.AddMinutes(1), Justifications.Of("Wrong participant"))
            .ShouldBeSuccess();

        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        enrollment.ExcludedAt.Should().BeNull();
        var correction = enrollment.CorrectedExclusions.Should().ContainSingle().Which;
        correction.Motive.Should().Be(motive);
        correction.ExcludedBy.Should().Be(author);
        correction.CorrectedBy.Should().Be(administrator);
        correction.ExcludedAt.Should().Be(now);
        correction.CorrectedAt.Should().Be(now.AddMinutes(1));
    }

    /// <summary>A late sheet still records a seat held earlier without manufacturing a mark.</summary>
    [Fact]
    public async Task MidOccurrenceExclusion_KeepsTheEarlierSheetAndOmitsTheNextOne()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var peer = await EnrollAsync(session);
        var author = UserId.Generate();
        var days = session.Occurrences.OrderBy(day => day.FirstStart).ToArray();
        var first = days[0];
        var now = first.FirstStart.AddMinutes(150);
        var sheet = AttendanceSheet.Open(session, first.Id, [enrollment, peer], first.FirstStart).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, author, now).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(enrollment.Id, 8, null, [], now), session.Status).ShouldBeSuccess();

        EnrollmentDomainService.Exclude(session, enrollment, author, session.TrainerId, false, Theft, now).ShouldBeSuccess();

        sheet.Entries.Single(entry => entry.EnrollmentId == enrollment.Id).Mark.Should().Be(AttendanceMark.Present);
        sheet.Evaluations.Should().ContainSingle();
        var late = AttendanceSheet.Open(session, first.Id, [enrollment, peer], now.AddMinutes(1)).ShouldBeSuccess();
        late.Entries.Single(entry => entry.EnrollmentId == enrollment.Id).Mark.Should().Be(AttendanceMark.NotRecorded);
        var next = AttendanceSheet.Open(session, days[1].Id, [enrollment, peer], days[1].FirstStart).ShouldBeSuccess();
        next.Entries.Should().ContainSingle().Which.EnrollmentId.Should().Be(peer.Id);
        peer.Status.Should().Be(EnrollmentStatus.Confirmed);
        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Two different severities qualify in either order. A correction removes only the chosen warning.</summary>
    [Theory]
    [InlineData("Minor", "Serious")]
    [InlineData("Serious", "Minor")]
    public async Task MixedReprimands_AreEffectiveUntilAnAdministratorCorrectsOne(string first, string second)
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var now = session.Occurrences.Min(item => item.FirstStart);
        var teacher = UserId.Generate();
        var administrator = UserId.Generate();
        var minorOrSerious = ReprimandSeverity.Create(first).ShouldBeSuccess();
        var other = ReprimandSeverity.Create(second).ShouldBeSuccess();
        DisciplinaryJustification.Create(" ").ShouldContainError(EnrollmentErrorCodes.InvalidExplanation);
        enrollment.Reprimands.Should().BeEmpty();

        EnrollmentDomainService.RecordReprimand(session, enrollment, teacher, session.TrainerId, false,
            minorOrSerious, now, Justifications.Of("First incident")).ShouldBeSuccess();
        EnrollmentDomainService.RecordReprimand(session, enrollment, administrator, null, true,
            other, now.AddMinutes(1), Justifications.Of("Second incident")).ShouldBeSuccess();
        var at = now.AddMinutes(2);
        Reprimand.IsThresholdMet(enrollment.Reprimands, at).Should().BeTrue();
        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);

        EnrollmentDomainService.CorrectReprimand(session, enrollment, teacher, false, 0, Justifications.Of("Mistake"), at)
            .ShouldContainError(EnrollmentErrorCodes.NotAuthorized);
        DisciplinaryJustification.Create(null).ShouldContainError(EnrollmentErrorCodes.InvalidExplanation);
        Reprimand.IsThresholdMet(enrollment.Reprimands, at).Should().BeTrue();
        EnrollmentDomainService.CorrectReprimand(session, enrollment, administrator, true, 0, Justifications.Of("Wrong participant"), at)
            .ShouldBeSuccess();
        EnrollmentDomainService.CorrectReprimand(session, enrollment, administrator, true, 0, Justifications.Of("Other"), at)
            .ShouldContainError(EnrollmentErrorCodes.InvalidReprimand);
        Reprimand.IsThresholdMet(enrollment.Reprimands, at).Should().BeFalse();
        Reprimand.IsThresholdMet(enrollment.Reprimands, at.AddTicks(-1)).Should().BeTrue();
        var corrected = enrollment.Reprimands.First();
        corrected.Justification.Text.Should().Be("First incident");
        corrected.CorrectedBy.Should().Be(administrator);
        corrected.CorrectionReason!.Text.Should().Be("Wrong participant");
        corrected.RecordedBy.Should().Be(teacher);
        enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Count 31 local days from the day after handover, including a Brussels clock change.</summary>
    [Theory]
    [InlineData("InPerson", "Handwritten", false)]
    [InlineData("Video", "Electronic", true)]
    public async Task Document_RefusalCanBeReversedWithoutExtendingTheDeadline(string mode, string method, bool late)
    {
        var (session, _) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        var author = UserId.Generate();
        var start = session.Occurrences.Single().FirstStart;
        var at = new DateTimeOffset(2027, 10, 1, 22, 30, 0, TimeSpan.Zero);
        var midnight = new DateTimeOffset(2027, 11, 2, 23, 0, 0, TimeSpan.Zero);
        EnrollmentDomainService.Exclude(session, enrollment, author, session.TrainerId, false, Theft, start)
            .ShouldBeSuccess();

        EnrollmentDomainService.RecordExclusionDocument(session, enrollment, author, null, true, HandoverStep.Create(method).ShouldBeSuccess(), at)
            .ShouldContainError(EnrollmentErrorCodes.InvalidDocument);
        EnrollmentDomainService.RecordExclusionDocument(session, enrollment, author, null, true, HandoverStep.Create(mode).ShouldBeSuccess(), at)
            .ShouldBeSuccess();
        EnrollmentDomainService.RecordExclusionDocument(session, enrollment, author, null, true, HandoverStep.Refused, at)
            .ShouldBeSuccess();
        EnrollmentDomainService.RecordExclusionDocument(session, enrollment, author, null, true, HandoverStep.Create(mode).ShouldBeSuccess(), at.AddDays(2))
            .ShouldContainError(EnrollmentErrorCodes.InvalidDocument);
        enrollment.ExclusionDocument!.CanPay.Should().BeFalse();

        var signed = late ? midnight : midnight.AddTicks(-1);
        EnrollmentDomainService.RecordExclusionDocument(session, enrollment, author, null, true, HandoverStep.Create(method).ShouldBeSuccess(), signed)
            .ShouldBeSuccess();
        var document = enrollment.ExclusionDocument!;
        document.DeliveredAt.Should().Be(at);
        document.RefusedAt.Should().Be(at);
        document.SignedAt.Should().Be(signed);
        document.SignatureDeadline.Should().Be(new DateOnly(2027, 11, 2));
        document.CanPay.Should().Be(!late);
        EnrollmentDomainService.RecordExclusionDocument(session, enrollment, author, null, true, HandoverStep.Refused, midnight)
            .ShouldContainError(EnrollmentErrorCodes.InvalidDocument);
        enrollment.ExclusionDocument.Should().BeSameAs(document);
        enrollment.Status.Should().Be(EnrollmentStatus.Excluded);
        enrollment.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<EnrollmentEndedDomainEvent>();
    }

    /// <summary>The reserved seat can be restored after completion without changing existing marks or occupancy.</summary>
    [Fact]
    public async Task CorrectionAfterCompletion_RestoresMissingRowsWithoutInventingAttendance()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var admin = UserId.Generate();
        var days = session.Occurrences.OrderBy(item => item.FirstStart).ToArray();
        var first = days[0];
        var second = days[1];
        var originalOccupancy = second.Occupancy;
        var firstSheet = AttendanceSheet.Open(session, first.Id, [enrollment], first.FirstStart).ShouldBeSuccess();
        firstSheet.RecordMark(enrollment.Id, AttendanceMark.Present, admin, first.FirstStart).ShouldBeSuccess();
        EnrollmentDomainService.Exclude(session, enrollment, admin, null, true, Theft, first.FirstStart).ShouldBeSuccess();
        var later = AttendanceSheet.Open(session, second.Id, [enrollment], second.FirstStart).ShouldBeSuccess();
        later.Entries.Should().BeEmpty();
        firstSheet.Close(first.Schedule.EndsAt).ShouldBeSuccess();
        later.Close(second.Schedule.EndsAt).ShouldBeSuccess();
        session.Complete([first.Id, second.Id]).ShouldBeSuccess();
        var now = second.Schedule.EndsAt.AddDays(1);
        enrollment.Status.Should().Be(EnrollmentStatus.Excluded);
        EnrollmentDomainService.Reinstate(session, enrollment, admin, true, now, Justifications.Of("Mistaken identity")).ShouldBeSuccess();
        firstSheet.RestoreParticipant(enrollment, now).ShouldBeSuccess();
        later.RestoreParticipant(enrollment, now).ShouldBeSuccess();
        later.Entries.Should().ContainSingle();
        later.RestoreParticipant(enrollment, now).ShouldBeSuccess();
        later.Entries.Should().ContainSingle().Which.Mark.Should().Be(AttendanceMark.NotRecorded);
        firstSheet.Entries.Should().ContainSingle().Which.Mark.Should().Be(AttendanceMark.Present);
        second.Occupancy.Should().Be(originalOccupancy);
        enrollment.ExcludedAt.Should().BeNull();
        enrollment.CorrectedExclusions.Should().ContainSingle().Which.Justification.Text.Should().Be("Mistaken identity");
    }

    private static TrainingOccurrence LastClassOf(TrainingSession session)
        => session.Occurrences.MaxBy(day => day.Schedule.StartsAt)!;

    // Calls the class off without a new date, an hour before it was due to start.
    private static void Postpone(TrainingSession session, TrainerCalendar calendar, TrainingOccurrence day)
        => TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, day.Id, day.Schedule.StartsAt.AddHours(-1))
            .ShouldBeSuccess();

    private static async Task<Enrollment> EnrollAsync(TrainingSession session)
    {
        var enrollment = (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(),
            null, DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now))
            .ShouldBeSuccess();
        enrollment.ClearDomainEvents();
        session.ClearDomainEvents();
        return enrollment;
    }
}
