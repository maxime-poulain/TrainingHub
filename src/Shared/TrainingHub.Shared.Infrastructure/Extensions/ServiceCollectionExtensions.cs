using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Infrastructure.Email;
using TrainingHub.Shared.Infrastructure.Queries;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;

namespace TrainingHub.Shared.Infrastructure.Extensions;

/// <summary>
/// Registers the infrastructure every module shares: the Identity store's ports, the email and
/// object storage adapters, the EF Core interceptors and the domain event dispatcher.
/// </summary>
/// <remarks>
/// Nothing here names a module. What a module owns — its context, its repositories, its consumers
/// — is registered by that module, and so is the outbox, by the module whose context hosts it
/// (ADR 0109).
/// </remarks>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the shared infrastructure.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration the options are read from.</param>
    /// <returns>The same collection, so the call chains.</returns>
    public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // The public origin every emailed link is built on — the reset link, the verification link
        // and the training a notice names — required and checked whole at start-up, in the mold of
        // SmtpOptions and ObjectStorageOptions: a host that cannot say where its web front door is
        // would mail people links into nowhere (ADR 0084, ADR 0137).
        services.AddOptions<PublicSiteOptions>()
            .Bind(configuration.GetSection(PublicSiteOptions.SectionName))
            .Validate(
                site => !string.IsNullOrWhiteSpace(site.BaseAddress),
                $"Missing configuration value '{PublicSiteOptions.SectionName}:{nameof(PublicSiteOptions.BaseAddress)}'.")
            .Validate(
                site => Uri.TryCreate(site.BaseAddress, UriKind.Absolute, out _),
                $"'{PublicSiteOptions.SectionName}:{nameof(PublicSiteOptions.BaseAddress)}' must be an absolute URL.")
            .ValidateOnStart();

        return services
            .AddScoped<IDomainEventDispatcher, MediatorDomainEventDispatcher>()
            // Whether an account has proven its address: a handful of columns of the Identity
            // store, read on the authorization path before any use case runs (ADR 0090).
            .AddScoped<IAccountVerificationQuery, AccountVerificationQuery>()
            // The recovery credential's store (ADR 0084) — a writing port in the search indexer's
            // mold rather than a read port: the consumer that issues a reset link and the API flow
            // that redeems one both write the Identity store, through this port's own save and
            // never through the unit of work.
            .AddScoped<IPasswordResetTokenStore, PasswordResetTokenStore>()
            // The verification credential's store (ADR 0090) — the second writing port into the
            // Identity store, deliberately not merged with the reset store: shared primitives,
            // separate meanings.
            .AddScoped<IEmailVerificationTokenStore, EmailVerificationTokenStore>()
            // The preference's writing half (ADR 0091), in the two credential stores' mold and
            // for their reason: it writes the Identity store through that context's own save.
            .AddScoped<IAccountLanguageStore, AccountLanguageStore>()
            // The holder's name (ADR 0126), the same mold again: a fact about the account, which a
            // member who is nobody's trainer needs as much as a trainer does.
            .AddScoped<IAccountNameStore, AccountNameStore>()
            .AddScoped<IAccountSearch, AccountSearch>()
            // The four consumers that answer an account's own facts: the two that guard its
            // recovery (ADR 0084), the one that mails the verification link (ADR 0090), and the
            // farewell that closes its erasure (ADR 0085).
            .AddScoped<IIntegrationEventHandler<PasswordResetRequestedIntegrationEvent>,
                SendPasswordResetLinkWhenPasswordResetRequestedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<EmailVerificationRequestedIntegrationEvent>,
                SendVerificationLinkWhenEmailVerificationRequestedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<PasswordChangedIntegrationEvent>,
                SendPasswordChangedNoticeWhenPasswordChangedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<AccountErasedIntegrationEvent>,
                SendErasureNoticeWhenAccountErasedIntegrationEventHandler>()
            .AddObjectStorage(configuration)
            // The email port's real adapter (ADR 0031), called by the outbox's consumers after the
            // commit — the worker delivers the facts, and this port acts on them (ADR 0002, ADR 0025).
            .AddEmailDelivery(configuration)
            .AddScoped<DomainEventInterceptor>()
            // The system clock, injected so the audit stamps can be driven by a test.
            .AddSingleton(TimeProvider.System)
            .AddSingleton<AuditableEntitiesInterceptor>();
    }
}
