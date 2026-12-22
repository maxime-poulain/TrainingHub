using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>The answers and the attendance a survey is judged on.</summary>
public static class Surveys
{
    /// <summary>Four ratings, in the order of the themes.</summary>
    public static FeedbackAnswer Answer(int content, int trainer, int organization, int recommendation)
        => FeedbackAnswer.Create(content, trainer, organization, recommendation).ShouldBeSuccess();

    /// <summary>The same rating for the four themes.</summary>
    public static FeedbackAnswer Answer(int rating) => Answer(rating, rating, rating, rating);

    /// <summary>The sheet of one class, attested as given, where every enrollment expected there has the same mark.</summary>
    public static AttendanceSheet GivenClass(TrainingSession session, int day, AttendanceMark mark, params Enrollment[] enrollments)
    {
        var occurrence = session.Occurrences.OrderBy(planned => planned.FirstStart).ElementAt(day);
        var sheet = AttendanceSheet.Open(session, occurrence.Id, enrollments, occurrence.Schedule.StartsAt).ShouldBeSuccess();
        foreach (var enrollmentId in sheet.Entries.Select(entry => entry.EnrollmentId).ToArray())
        {
            sheet.RecordMark(enrollmentId, mark, UserId.Generate(), occurrence.Schedule.StartsAt).ShouldBeSuccess();
        }

        sheet.Close(occurrence.Schedule.EndsAt).ShouldBeSuccess();
        return sheet;
    }

    /// <summary>Every class of the session was given, so it can become completed.</summary>
    public static void Complete(TrainingSession session)
        => session.Complete([.. session.Occurrences.Select(occurrence => occurrence.Id)]).ShouldBeSuccess();

    /// <summary>An approved break over some classes in a row, back at the one after them (ADR 0199).</summary>
    public static void TakeBreak(TrainingSession session, Enrollment enrollment, params int[] missed)
    {
        var shown = session.Occurrences.OrderBy(planned => planned.FirstStart)
            .Select(planned => BreakOccurrence.Create(planned.Id, planned.Schedule.StartsAt).ShouldBeSuccess())
            .ToArray();
        EnrollmentDomainService.RequestBreak(
            session, enrollment, [.. missed.Select(day => shown[day])], shown[missed.Max() + 1], Moments.Now).ShouldBeSuccess();
        EnrollmentDomainService.DecideBreak(
            session, enrollment, session.TrainerId, Moments.Now, true, Moments.Now).ShouldBeSuccess();
    }

    /// <summary>An on-site seat taken by a verified member.</summary>
    public static Enrollment Enroll(TrainingSession session, UserId? participant = null)
        => EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), participant ?? UserId.Generate(), null,
                Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects.DeliveryChoice.Onsite,
                new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)
            .GetAwaiter().GetResult()
            .ShouldBeSuccess();
}
