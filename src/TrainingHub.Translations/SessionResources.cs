namespace TrainingHub.Translations;

/// <summary>
/// Marker for the trainer's session surface's words — a training's sessions, planning their days,
/// describing how they are delivered, and publishing them.
/// </summary>
/// <remarks>
/// Never instantiated and holding nothing: <c>IStringLocalizer&lt;SessionResources&gt;</c> uses the
/// type to find the resource files sitting beside it, one per language. See ADR 0089.
/// </remarks>
public sealed class SessionResources;
