namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>The protocol names shared by evaluations and enrollment refusals (ADR 0147).</summary>
internal static class ConductMotives
{
    internal const string Other = "Other";

    internal static IReadOnlyList<string> All { get; } =
    [
        "NotActive", "NotProactive", "DisturbsOthers", "ArrivesLate",
        "RepeatedAbsences", "DisrespectfulBehavior", Other
    ];
}
