using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Projections;

/// <summary>Grades are averaged by enrollment after checking attendance on each occurrence.</summary>
public sealed class EvaluationProjectionTests
{
    /// <summary>A missing grade contributes nothing. Zero counts, and revisions do not increase the divisor.</summary>
    [Fact]
    public async Task TheMeanCountsOnlyTheLatestRecordedGradeForEachDay()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var ada = PublishedSessions.Enroll(session, UserId.Generate());
        var grace = PublishedSessions.Enroll(session, UserId.Generate());
        var accounts = new Mock<IAccountNameStore>();
        accounts.Setup(store => store.FindManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, AccountHolderName> { [ada.Participant.Value] = new("Ada", "Lovelace") });
        var sheets = session.Occurrences.OrderBy(day => day.Schedule.StartsAt)
            .Select(day => AttendanceSheet.Open(session, day.Id, [ada, grace], day.Schedule.StartsAt).ShouldBeSuccess())
            .ToArray();
        foreach (var sheet in sheets)
        {
            sheet.RecordMark(ada.Id, AttendanceMark.Late, UserId.Generate(), sheet.Schedule.StartsAt).ShouldBeSuccess();
            sheet.RecordMark(grace.Id, AttendanceMark.Present, UserId.Generate(), sheet.Schedule.StartsAt).ShouldBeSuccess();
        }

        var first = sheets[0];
        var second = sheets[1];
        first.Evaluate(Evaluations.Of(ada.Id, 0, "Review", [], first.Schedule.StartsAt), session.Status)
            .ShouldBeSuccess();
        second.Evaluate(Evaluations.Of(ada.Id, 8, null, [], second.Schedule.StartsAt), session.Status)
            .ShouldBeSuccess();
        second.Evaluate(Evaluations.Of(ada.Id, 7, null, [], second.Schedule.EndsAt), session.Status).ShouldBeSuccess();
        var register = await sheets.ToEvaluationsAsync([ada, grace], session.Status, accounts.Object,
            first.EvaluationDeadline, CancellationToken.None);

        var rows = register.Entries.Where(row => row.EnrollmentId == ada.Id.Value).ToList();
        rows.Select(row => row.Score).Should().Equal(0, 7);
        rows.Select(row => row.IsProvisional).Should().Equal(false, true);
        rows.Should().AllSatisfy(row =>
        {
            row.Firstname.Should().Be("Ada");
            row.GradeCount.Should().Be(2);
            row.Average.Should().Be(3.5m);
        });
        var ungraded = register.Entries.Where(row => row.EnrollmentId == grace.Id.Value).ToList();
        ungraded.Should().HaveCount(2);
        ungraded.Should().AllSatisfy(row =>
        {
            row.Score.Should().BeNull();
            row.Average.Should().BeNull();
            row.GradeCount.Should().Be(0);
            row.IsProvisional.Should().BeFalse();
        });

        second.RecordMark(ada.Id, AttendanceMark.Absent, UserId.Generate(), first.EvaluationDeadline).ShouldBeSuccess();
        second.Evaluate(Evaluations.Of(grace.Id, 9, null, [], first.EvaluationDeadline), session.Status)
            .ShouldBeSuccess();
        first.Evaluate(Evaluations.Of(grace.Id, 7, null, [], first.EvaluationDeadline), session.Status)
            .ShouldContainError(AttendanceSheetErrorCodes.EvaluationClosed);
        var final = await sheets.ToEvaluationsAsync([ada, grace], session.Status, accounts.Object,
            second.EvaluationDeadline, CancellationToken.None);
        var onlyGrade = final.Entries.Should().ContainSingle(row => row.EnrollmentId == ada.Id.Value).Which;
        onlyGrade.Average.Should().Be(0m);
        onlyGrade.GradeCount.Should().Be(1);
        final.Entries.Where(row => row.EnrollmentId == grace.Id.Value).Should().AllSatisfy(row =>
        {
            row.Average.Should().Be(9m);
            row.GradeCount.Should().Be(1);
            row.CanEvaluate.Should().BeFalse();
        });
    }

    /// <summary>Expired grades disappear from both totals before any background removal.</summary>
    [Fact]
    public async Task ExpiryExcludesGradesAndPrivateDetailsBeforeCleanup()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var member = PublishedSessions.Enroll(session, UserId.Generate());
        var accounts = new Mock<IAccountNameStore>();
        accounts.Setup(store => store.FindManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, AccountHolderName>());
        var sheets = session.Occurrences.OrderBy(day => day.Schedule.StartsAt)
            .Select(day => AttendanceSheet.Open(session, day.Id, [member], day.Schedule.StartsAt).ShouldBeSuccess())
            .ToArray();
        foreach (var sheet in sheets)
        {
            sheet.RecordMark(member.Id, AttendanceMark.Present, UserId.Generate(), sheet.Schedule.StartsAt).ShouldBeSuccess();
        }

        var first = sheets[0];
        var second = sheets[1];
        first.RecordObservation(member.Id, Evaluations.Observation("Confidential", first.Schedule.EndsAt)).ShouldBeSuccess();
        first.Evaluate(Evaluations.Of(member.Id, 8, "Private", ["Other"], first.Schedule.EndsAt), session.Status)
            .ShouldBeSuccess();
        second.Evaluate(Evaluations.Of(member.Id, 0, "Review", [], second.Schedule.EndsAt), session.Status)
            .ShouldBeSuccess();
        var deadline = first.Schedule.EndsAt.AddMonths(12);

        var partial = await sheets.ToEvaluationsAsync([member], session.Status, accounts.Object, deadline, CancellationToken.None);
        var expired = partial.Entries.Should().ContainSingle(row => row.TrainingOccurrenceId == first.TrainingOccurrenceId.Value).Which;
        expired.Score.Should().BeNull();
        expired.Motives.Should().BeEmpty();
        expired.Comment.Should().BeNull();
        expired.IsNegative.Should().BeFalse();
        expired.Average.Should().Be(0m);
        expired.GradeCount.Should().Be(1);

        var final = await sheets.ToEvaluationsAsync([member], session.Status, accounts.Object,
            second.Schedule.EndsAt.AddMonths(12), CancellationToken.None);
        final.Entries.Should().HaveCount(2).And.AllSatisfy(row =>
        {
            row.Average.Should().BeNull();
            row.GradeCount.Should().Be(0);
        });

        var attendance = await first.ToDtoAsync([member], [first, second], accounts.Object, deadline);
        attendance.Entries.Should().ContainSingle().Which.Observations.Should().BeEmpty();
        var hidden = await first.ToDtoAsync([member], [first, second], accounts.Object, first.Schedule.EndsAt.AddMonths(24));
        hidden.Entries.Should().BeEmpty();
        first.Evaluations.Should().ContainSingle();
        first.Entries.Single().Observations.Should().ContainSingle();
    }
}
