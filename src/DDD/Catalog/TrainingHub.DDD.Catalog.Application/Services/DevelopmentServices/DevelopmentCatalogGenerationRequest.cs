namespace TrainingHub.DDD.Catalog.Application.Services.DevelopmentServices;

/// <summary>
/// Asks that made-up trainers be added to a development database.
/// </summary>
public sealed class DevelopmentCatalogGenerationRequest
{
    /// <summary>
    /// How many trainers to add.
    /// </summary>
    public int Trainers { get; init; }
}
