using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>Both application styles use the same holiday calendar and availability check.</summary>
public sealed class OccurrencePreviewRules
{
    /// <summary>A preview belongs to Scheduling and is shared by the two hosts.</summary>
    [Fact]
    [ArchitectureRule("0177", "Both hosts use the same Scheduling preview")]
    public void BothHosts_UseTheSharedPreview()
    {
        var callers = CompiledCalls.To(Solution.Backend, nameof(OccurrencePreviewRequest),
            nameof(OccurrencePreviewRequest.Preview));

        callers.Select(caller => $"{caller.Owner.Split('.')[^1]}.{caller.Name}")
            .Should().BeEquivalentTo(
                ["TrainingSessionApplicationService.GetOccurrencePreviewAsync",
                    "GetOccurrencePreviewByTrainingSessionIdQueryHandler.Handle"],
                "the two hosts must agree on eligible dates and conflicts (ADR 0177)");
    }
}
