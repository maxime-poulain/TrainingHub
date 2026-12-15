namespace TrainingHub.Translations;

/// <summary>
/// Marker for the enrollment surface's words — the sessions a training is offered in, enrolling,
/// and a member's own enrollments.
/// </summary>
/// <remarks>
/// Never instantiated and holding nothing: <c>IStringLocalizer&lt;EnrollmentResources&gt;</c> uses
/// the type to find the resource files sitting beside it, one per language. See ADR 0089.
/// </remarks>
public sealed class EnrollmentResources;
