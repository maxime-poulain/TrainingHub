using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Api.Contracts.Errors;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Api.Tests.Http;

/// <summary>
/// Refuses a request in a language, through the real funnel and the real catalog.
/// </summary>
/// <remarks>
/// Public because each context proves its own refusals in its own suite: this project names no
/// context (ADR 0109).
/// </remarks>
public static class LocalizedProblem
{
    /// <summary>Runs the funnel under a culture, against the real localizer, and restores it.</summary>
    /// <param name="language">The language of the request.</param>
    /// <param name="errors">Why the request is refused.</param>
    /// <returns>The problem document the caller reads.</returns>
    public static ProblemDetails For(string language, params Error[] errors)
    {
        using var services = new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .BuildServiceProvider();

        var controller = new Probe
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = services }
            }
        };
        controller.HttpContext.Request.Path = "/trainings";

        var (culture, words) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

        try
        {
            var result = (ObjectResult)controller.Problem(StatusCodes.Status409Conflict, errors);

            return (ProblemDetails)result.Value!;
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, words);
        }
    }

    /// <summary>The refusals of a problem document, as the funnel wrote them.</summary>
    /// <param name="problem">The problem document.</param>
    /// <returns>The refusals.</returns>
    public static IReadOnlyList<ErrorHttpResponse> DomainErrors(this ProblemDetails problem)
    {
        ArgumentNullException.ThrowIfNull(problem);

        return (IReadOnlyList<ErrorHttpResponse>)problem.Extensions[ProblemResultExtensions.DomainErrorsExtension]!;
    }

    /// <summary>The barest controller the extension can be exercised through.</summary>
    internal sealed class Probe : ControllerBase;
}
