using System.Text.Json;
using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>Protects the published vocabulary while internal Scheduling names change.</summary>
public sealed class SchedulingVocabularyRules
{
    /// <summary>Clients read the original enrollment flag and branch on the original error codes.</summary>
    [Fact]
    [ArchitectureRule("0174", "Scheduling keeps its published enrollment flag and error codes")]
    public void InternalNamesPreserveThePublishedVocabulary()
    {
        var response = JsonSerializerOptions.Web.GetTypeInfo(typeof(TrainingSessionHttpResponse));
        response.Properties.Should().ContainSingle(property =>
            property.Name == "enrollmentHasBegun" && property.PropertyType == typeof(bool));
        response.Properties.Should().NotContain(property => property.Name == "hasEverHadAnEnrollment");

        TrainingSessionErrorCodes.SessionKeptForParticipants.Value.Should().Be("TrainingSession.TrainingWithdrawn");
        TrainingSessionErrorCodes.EnrollmentHasBegun.Value.Should().Be("TrainingSession.EnrollmentHasBegun");
        AttendanceSheetErrorCodes.OccurrenceNotHeld.Value.Should().Be("AttendanceSheet.DayNotHeld");
    }
}
