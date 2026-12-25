using System.Reflection;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Api.Development;
using TrainingHub.Shared.Api.Extensions;
using Xunit;

namespace TrainingHub.Shared.Api.Tests.Extensions;

/// <summary>
/// Where the development controllers exist, and where they do not (ADR 0219).
/// </summary>
public sealed class DevelopmentOnlyControllersTests
{
    /// <summary>
    /// Any environment but Development, removes the marked controllers and keeps the others.
    /// </summary>
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void OutsideDevelopment_TheMarkedControllers_AreRemoved(string environment) =>
        ControllersLeft(environment).Should().Equal(typeof(Ordinary));

    /// <summary>
    /// Development, keeps every controller.
    /// </summary>
    [Fact]
    public void InDevelopment_EveryController_Stays() =>
        ControllersLeft("Development").Should().Equal(typeof(Ordinary), typeof(Marked));

    private static IEnumerable<Type> ControllersLeft(string environment)
    {
        using var provider = new ServiceCollection()
            .AddSingleton<IHostEnvironment>(new Environment(environment))
            .AddDevelopmentOnlyControllers()
            .BuildServiceProvider();

        var application = new ApplicationModel();
        foreach (var type in new[] { typeof(Ordinary), typeof(Marked) })
        {
            application.Controllers.Add(new ControllerModel(type.GetTypeInfo(), []));
        }

        foreach (var convention in provider.GetRequiredService<IOptions<MvcOptions>>().Value.Conventions
                     .OfType<IApplicationModelConvention>())
        {
            convention.Apply(application);
        }

        return [.. application.Controllers.Select(controller => controller.ControllerType.AsType())];
    }

    private sealed class Ordinary;

    [DevelopmentOnly]
    private sealed class Marked;

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "tests";

        public string ContentRootPath { get; set; } = "/";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
