namespace TrainingHub.Shared.Api.Development;

/// <summary>
/// Marks a controller that exists in Development and nowhere else (ADR 0219).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class DevelopmentOnlyAttribute : Attribute;
