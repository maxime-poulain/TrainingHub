using TrainingHub.DDD.Catalog.Api.Mappings;
using TrainingHub.DDD.Catalog.Application.Services.DevelopmentServices;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Development;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Catalog.Api.Contracts.Development;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace TrainingHub.DDD.Catalog.Api.Controller;

/// <summary>
/// Fills a development database, on the layered stack.
/// </summary>
/// <remarks>
/// Anonymous, because it exists only on a developer's machine: outside Development the whole
/// controller is taken out of the application (ADR 0219).
/// </remarks>
[DevelopmentOnly]
public sealed class DevelopmentCatalogController(IDevelopmentCatalogApplicationService developmentCatalogApplicationService)
    : AnonymousControllerBase
{
    /// <summary>
    /// Adds made-up trainers, each with one to four trainings.
    /// </summary>
    /// <param name="request">How many trainers to add.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>204 No Content once every trainer is stored, 400 Bad Request otherwise.</returns>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GenerateAsync(
        [FromBody] GenerateDevelopmentCatalogHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await developmentCatalogApplicationService.GenerateAsync(request.ToRequest(), cancellationToken);

        return result.Match<IActionResult>(
            NoContent,
            errors => this.Problem(StatusCodes.Status400BadRequest, errors));
    }
}
