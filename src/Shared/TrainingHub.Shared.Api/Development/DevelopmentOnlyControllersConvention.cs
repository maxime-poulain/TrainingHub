using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace TrainingHub.Shared.Api.Development;

/// <summary>
/// Takes every <see cref="DevelopmentOnlyAttribute"/> controller out of the application, so that
/// its routes do not exist at all (ADR 0219).
/// </summary>
/// <remarks>
/// Removing the controller, rather than refusing inside the action, means there is nothing to
/// reach: the address answers 404 like any other that was never mapped.
/// </remarks>
public sealed class DevelopmentOnlyControllersConvention : IApplicationModelConvention
{
    /// <summary>
    /// Removes the marked controllers from the application model.
    /// </summary>
    /// <param name="application">The model MVC built from the discovered controllers.</param>
    public void Apply(ApplicationModel application)
    {
        ArgumentNullException.ThrowIfNull(application);

        var marked = application.Controllers
            .Where(controller => controller.ControllerType.IsDefined(typeof(DevelopmentOnlyAttribute), inherit: false))
            .ToList();

        foreach (var controller in marked)
        {
            application.Controllers.Remove(controller);
        }
    }
}
