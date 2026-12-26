using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.GeneratedClients;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

namespace TrainingHub.Blazor.Client.Extensions;

/// <summary>
/// The browser's services. Registered by the WebAssembly entry point, and by nothing else.
/// </summary>
/// <remarks>
/// The host prerenders only the catalog routes, including <c>/</c> (ADR 0072 and ADR 0074).
/// The host registers its own services for those pages and their layout in <c>Program.cs</c>.
/// Keeping these registrations separate prevents the browser's <c>Api</c> client from
/// interfering with the BFF's API client.
/// </remarks>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers everything the client needs.
    /// </summary>
    public static IServiceCollection AddDependencies(this IServiceCollection services)
    {
        return services
            .AddServices()
            .AddTrainingHubBlazorClient();
    }

    /// <summary>
    /// Registers the generated HTTP clients behind the BFF.
    /// </summary>
    public static IServiceCollection AddTrainingHubBlazorClient(this IServiceCollection services)
    {
        // Both clients point at the origin that served the application. There is no
        // `Api:BaseAddress` in the browser's configuration any more, and that is the visible half
        // of the change: the front end cannot be pointed at an API at all — it calls its own
        // origin, and the host decides what sits behind /api. See ADR 0009.
        services.AddHttpClient(HttpClientNames.Api, (serviceProvider, client) =>
                client.BaseAddress = new Uri(Origin(serviceProvider), "api/"))
            .AddHttpMessageHandler<RequestedWithHandler>()
            // Second in the chain and mostly idle: it attaches the Turnstile token a contact
            // message deposited, and nothing on any other call (ADR 0083).
            .AddHttpMessageHandler<TurnstileTokenHandler>();

        services.AddHttpClient(HttpClientNames.Bff, (serviceProvider, client) =>
                client.BaseAddress = Origin(serviceProvider))
            .AddHttpMessageHandler<RequestedWithHandler>();

        // The generated clients keep talking to "the API" and know nothing of the proxy in front of
        // it: their paths are relative, so /Trainer becomes /api/Trainer with no generated code to
        // adjust. The one thing they cannot do is sign in — see BffSessionClient.
        services.AddHttpClient<ITrainerClient, TrainerClient>(HttpClientNames.Api);
        services.AddHttpClient<ITrainingClient, TrainingClient>(HttpClientNames.Api);
        services.AddHttpClient<IAuthClient, AuthClient>(HttpClientNames.Api);
        // Generated since the administrative endpoints landed and registered only now, because
        // nothing in the browser could reach them until there was a screen to ask from.
        services.AddHttpClient<IAdministrationClient, AdministrationClient>(HttpClientNames.Api);
        // The operator surface over the outbox, behind the same role and the same URL space
        // (ADR 0061).
        services.AddHttpClient<IOutboxClient, OutboxClient>(HttpClientNames.Api);
        // Generated since ADR 0059 and registered only now, for the reason the administrative
        // client gives above: nothing in the browser could reach the catalog until there was a
        // screen to ask from. It rides the same named client as the rest — the calls it makes carry
        // no token, and the proxy forwards its family of paths without asking for one, but they
        // still carry `X-Requested-With` and the forgery guard still applies (ADR 0062).
        services.AddHttpClient<ICatalogClient, CatalogClient>(HttpClientNames.Api);
        // Scheduling's two doors a member walks through (ADR 0128): the offer anybody reads, on the
        // proxy's second open family of paths, and the enrollments a member holds, behind a session.
        services.AddHttpClient<IOfferedSessionClient, OfferedSessionClient>(HttpClientNames.Api);
        // What participants think, on the proxy's third open family (ADR 0223).
        services.AddHttpClient<IReviewClient, ReviewClient>(HttpClientNames.Api);
        services.AddHttpClient<ICommentReportClient, CommentReportClient>(HttpClientNames.Api);
        services.AddHttpClient<IPersonalCalendarClient, PersonalCalendarClient>(HttpClientNames.Api);
        services.AddHttpClient<IEnrollmentClient, EnrollmentClient>(HttpClientNames.Api);
        services.AddHttpClient<IMakeUpClient, MakeUpClient>(HttpClientNames.Api);
        // The trainer's session screens: planning, describing and publishing a session (ADR 0117).
        services.AddHttpClient<IMakeUpRequestClient, MakeUpRequestClient>(HttpClientNames.Api);
        services.AddHttpClient<IParticipantHistoryClient, ParticipantHistoryClient>(HttpClientNames.Api);
        services.AddHttpClient<IAttendanceClient, AttendanceClient>(HttpClientNames.Api);
        services.AddHttpClient<IEnrollmentAdministrationClient, EnrollmentAdministrationClient>(HttpClientNames.Api);
        services.AddHttpClient<IAttendanceAdministrationClient, AttendanceAdministrationClient>(HttpClientNames.Api);
        services.AddHttpClient<ITrainerReplacementClient, TrainerReplacementClient>(HttpClientNames.Api);
        services.AddHttpClient<ITrainerReplacementAdministrationClient, TrainerReplacementAdministrationClient>(HttpClientNames.Api);
        services.AddHttpClient<IFeedbackClient, FeedbackClient>(HttpClientNames.Api);
        services.AddHttpClient<IFeedbackRightClient, FeedbackRightClient>(HttpClientNames.Api);
        services.AddHttpClient<IFeedbackAdministrationClient, FeedbackAdministrationClient>(HttpClientNames.Api);
        services.AddHttpClient<ICommentReportAdministrationClient, CommentReportAdministrationClient>(HttpClientNames.Api);
        services.AddHttpClient<IRoomClosureClient, RoomClosureClient>(HttpClientNames.Api);
        services.AddHttpClient<ITrainerCalendarClient, TrainerCalendarClient>(HttpClientNames.Api);
        services.AddHttpClient<ITrainingSessionClient, TrainingSessionClient>(HttpClientNames.Api);

        return services;
    }

    /// <summary>
    /// Registers the client-side services.
    /// </summary>
    public static IServiceCollection AddServices(this IServiceCollection services)
    {
        // IStringLocalizer over the resource assembly's satellite files. The words come out in
        // whatever the boot set DefaultThreadCurrentUICulture to — the language the server already
        // answered in, read back from the document (ADR 0088).
        services.AddLocalization();
        services.AddAuthorizationCore(SessionPolicies.AddTo);
        services.AddScoped<BffAuthenticationStateProvider>();
        services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<BffAuthenticationStateProvider>());
        // The same instance under its third face: what a page calls after signing in or out. An
        // interface rather than the concrete class, because the prerendering host answers it too —
        // with a no-op — and a layout that injected this provider could not render there (ADR 0072).
        services.AddScoped<IAuthenticationStateNotifier>(sp => sp.GetRequiredService<BffAuthenticationStateProvider>());
        services.AddScoped<IBffSessionClient, BffSessionClient>();
        services.AddScoped<IBffCultureClient, BffCultureClient>();

        // Scoped, so the standing is read once and shared by the layout and every page that binds a
        // control to it (ADR 0057). The same instance under a second face: the user menu asks the
        // same one read for the portrait's address, and two registrations would be two reads of one
        // document.
        services.AddScoped<TrainerStandingSource>();
        services.AddScoped<ITrainerStandingSource>(sp => sp.GetRequiredService<TrainerStandingSource>());
        services.AddScoped<ITrainerPortraitSource>(sp => sp.GetRequiredService<TrainerStandingSource>());
        services.AddTransient<RequestedWithHandler>();
        // The accessor is the one instance the dialog's page and the handler share; the handler
        // itself is transient like its sibling above (ADR 0083).
        services.AddSingleton<TurnstileTokenAccessor>();
        services.AddTransient<TurnstileTokenHandler>();
        return services;
    }

    /// <summary>The address the application was served from.</summary>
    /// <remarks>
    /// <see cref="IWebAssemblyHostEnvironment"/> rather than <c>NavigationManager</c>, which is
    /// scoped on a server and would throw here: <c>IHttpClientFactory</c> hands these delegates the
    /// root provider. Reaching for a service that exists only in the browser also says plainly
    /// where this registration belongs.
    /// </remarks>
    private static Uri Origin(IServiceProvider serviceProvider) =>
        new(serviceProvider.GetRequiredService<IWebAssemblyHostEnvironment>().BaseAddress);
}
