using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Catalog.Api.Contracts.Development;

/// <summary>
/// The body of <c>POST /DevelopmentCatalog</c>: how many made-up trainers to add.
/// </summary>
public sealed class GenerateDevelopmentCatalogHttpRequest
{
    /// <summary>
    /// The number of trainers to add, each with one to four trainings.
    /// </summary>
    [Range(1, 200)]
    public int Trainers { get; init; }
}
