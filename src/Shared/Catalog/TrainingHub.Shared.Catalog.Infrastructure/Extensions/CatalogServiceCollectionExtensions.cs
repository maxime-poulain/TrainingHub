using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Infrastructure.Extensions;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Catalog.Application.Catalog;
using TrainingHub.Shared.Catalog.Application.Development;
using TrainingHub.Shared.Catalog.Infrastructure.Development;
using TrainingHub.Shared.Catalog.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Catalog.Application.Photos;
using TrainingHub.Shared.Catalog.Application.Queries;
using TrainingHub.Shared.Catalog.Application.Search;
using TrainingHub.Shared.Catalog.Infrastructure.Photos;
using TrainingHub.Shared.Catalog.Infrastructure.Queries;
using TrainingHub.Shared.Catalog.Infrastructure.Repositories;
using TrainingHub.Shared.Catalog.Infrastructure.Search;
using TrainingHub.Shared.Catalog.Infrastructure.Storage;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace TrainingHub.Shared.Catalog.Infrastructure.Extensions;

/// <summary>
/// Registers the Training Catalog module's infrastructure.
/// </summary>
/// <remarks>
/// Everything that names a trainer or a training: the context and its unit of work, the
/// repositories and the ports they answer, the read ports, the search index, the portrait store,
/// the sixteen consumers that react to the catalog's facts — and the outbox, because this module's
/// context is the one that hosts its tables (ADR 0109).
/// </remarks>
public static class CatalogServiceCollectionExtensions
{
    /// <summary>
    /// Registers the catalog's database session, repositories, ports and consumers.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration the connection string is read from.</param>
    /// <returns>The same collection, so the call chains.</returns>
    public static IServiceCollection AddCatalogInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        return services
            .AddScoped<IUnitOfWork, UnitOfWork>()
            .AddScoped<ITrainerRepository, TrainerRepository>()
            .AddScoped<ITrainingRepository, TrainingRepository>()
            // Resolved through ITrainingRepository rather than registered a second time against
            // the same implementation: two registrations mean two instances per request, and the
            // only reason that was harmless is that both happened to share the DbContext.
            .AddScoped<IUniquenessTitleChecker>(serviceProvider =>
                (TrainingRepository)serviceProvider.GetRequiredService<ITrainingRepository>())
            .AddScoped<ITrainingCounter>(serviceProvider =>
                (TrainingRepository)serviceProvider.GetRequiredService<ITrainingRepository>())
            // The standing port answers about a trainer, so it is the trainer's repository that
            // implements it — resolved through ITrainerRepository for the same reason as above.
            .AddScoped<ITrainerStanding>(serviceProvider =>
                (TrainerRepository)serviceProvider.GetRequiredService<ITrainerRepository>())
            // The verification port answers about the account behind a trainer, which is a row of
            // the Identity store — so its adapter is a class of its own rather than a repository
            // method, and the only domain-port adapter that opens both stores (ADR 0090).
            .AddScoped<ITrainerVerification, TrainerVerification>()
            // The read side of six questions that used to cost a whole aggregate, or would have:
            // who owns this training, which trainer is behind this Identity user, where a trainer
            // is reachable as a person, where they are reachable as a professional, what a page of
            // trainers is called, and whether a trainer is under suspension. Each answer is a
            // handful of columns, and none of these ports can write — which is what a post-commit
            // consumer may hold (ADR 0056). Two of them are read on the authorization path, before
            // any use case runs (ADR 0053).
            //
            // The fourth and the third are deliberately not one port: an account address is a
            // credential and a contact address is something a trainer published, and keeping them
            // apart here is what keeps a sanction and a visitor's message from ever reaching the
            // wrong one (ADR 0082).
            .AddScoped<ITrainingOwnerQuery, TrainingOwnerQuery>()
            .AddScoped<ITrainerIdentityQuery, TrainerIdentityQuery>()
            .AddScoped<IActiveTrainerAccountQuery, ActiveTrainerAccountQuery>()
            .AddScoped<ITrainerAccountQuery, TrainerAccountQuery>()
            .AddScoped<ITrainerContactQuery, TrainerContactQuery>()
            .AddScoped<ITrainerNamesQuery, TrainerNamesQuery>()
            .AddScoped<ITrainerStandingQuery, TrainerStandingQuery>()
            // The second question another bounded context asks this one, whether a training is on
            // offer; the first is ITrainingOwnerQuery above, which the Catalog's own policy asks
            // too. Both are declared where no context is named and answered here, because the
            // context that asks may not reference this one (ADR 0116, ADR 0119, ADR 0120).
            .AddScoped<ITrainingOfferQuery, TrainingOfferQuery>()
            // The third, the price a training suggests, which a new session starts from (ADR 0125).
            .AddScoped<ITrainingIndicativePriceQuery, TrainingIndicativePriceQuery>()
            .AddScoped<ITrainingTitleQuery, TrainingTitleQuery>()
            // What a member confirms before taking a seat (ADR 0203).
            .AddScoped<ITrainingPrerequisitesQuery, TrainingPrerequisitesQuery>()
            // The language an account reads in (ADR 0091), asked where a notice's recipient is
            // resolved by nothing else — the four facts that carry their own address. The six
            // other notices read it beside that address, so they ask no port of their own. Its
            // adapter is registered here because it answers by trainer as well as by account,
            // which takes this module's context.
            .AddScoped<IAccountLanguageQuery, AccountLanguageQuery>()
            // The outbox lives in this module's database, so this module hosts it: the publisher
            // stages a fact in the session the unit of work above saves through (ADR 0002).
            .AddOutbox<TrainingContext, IUnitOfWork>(configuration)
            // The sixteen consumers of the catalog's facts — the policies that used to run inside
            // the transaction, reattached after the commit, the six that answer a sanction
            // (ADR 0056), the one that carries a visitor's message to a trainer (ADR 0082), and
            // the portrait's collector that closes an erasure (ADR 0085).
            .AddScoped<IIntegrationEventHandler<TrainerCreatedIntegrationEvent>,
                SendWelcomeEmailWhenTrainerCreatedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainerContactEmailChangedIntegrationEvent>,
                NotifyPreviousAddressWhenTrainerContactEmailChangedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainerSuspendedIntegrationEvent>,
                SendSuspensionNoticeWhenTrainerSuspendedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainerSuspendedIntegrationEvent>,
                HideCatalogWhenTrainerSuspendedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainerReinstatedIntegrationEvent>,
                SendReinstatementNoticeWhenTrainerReinstatedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainerReinstatedIntegrationEvent>,
                ShowCatalogWhenTrainerReinstatedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainerContactedIntegrationEvent>,
                SendContactMessageWhenTrainerContactedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingCreatedIntegrationEvent>,
                IndexTrainingWhenTrainingCreatedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingEditedIntegrationEvent>,
                ReindexTrainingWhenTrainingEditedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingTransferredIntegrationEvent>,
                ReindexTrainingWhenTrainingTransferredIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingTransferredIntegrationEvent>,
                SendTransferNoticesWhenTrainingTransferredIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingPublishedIntegrationEvent>,
                IndexTrainingWhenTrainingPublishedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingUnpublishedIntegrationEvent>,
                RemoveTrainingFromIndexWhenTrainingUnpublishedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingWithheldIntegrationEvent>,
                SendWithholdingNoticeWhenTrainingWithheldIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingWithheldIntegrationEvent>,
                RemoveTrainingFromIndexWhenTrainingWithheldIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainingDeletedIntegrationEvent>,
                RemoveTrainingFromIndexWhenTrainingDeletedIntegrationEventHandler>()
            .AddScoped<IIntegrationEventHandler<TrainerDeletedIntegrationEvent>,
                RemovePortraitWhenTrainerDeletedIntegrationEventHandler>()
            // Registered through the registry of migrated contexts, so the start-up step and the
            // readiness probes hear of this context without naming it (ADR 0109).
            .AddMigratedDbContext<TrainingContext>((serviceProvider, options) =>
            {
                options.UseSqlServer(configuration.GetConnectionString("TrainingContext"))
                    .AddInterceptors(
                        serviceProvider.GetRequiredService<DomainEventInterceptor>(),
                        serviceProvider.GetRequiredService<AuditableEntitiesInterceptor>());

                // Parameter values (emails, names, bios…) only ever reach the
                // logs in Development; production logs stay free of personal data.
                if (serviceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment())
                {
                    options.EnableSensitiveDataLogging();
                }
            })
            // Trainers' portraits, over the shared object store: the store speaks keys and bytes,
            // and this adapter is the one place that knows a key is a trainer and a photo.
            .AddSingleton<ITrainerPhotoStore, TrainerPhotoStore>()
            // The one decoder in the product (ADR 0063). Singleton because it holds nothing: every
            // call allocates its own bitmaps and disposes them, and the type has no field at all.
            .AddSingleton<IPhotoSanitizer, SkiaSharpPhotoSanitizer>()
            // The search port's real adapter (ADR 0059), called by the consumers above after the
            // commit. Scoped rather than singleton, now that the index is two tables of this
            // database and the adapter holds the session that writes them.
            .AddScoped<ITrainingSearchIndexer, TrainingSearchIndexer>()
            .AddScoped<ITrainingSearchQuery, TrainingSearchQuery>()
            // The catalog's read by identifier: visibility from the index, content from the write
            // model, and the two never confused (ADR 0062).
            .AddScoped<ICatalogDetailQuery, CatalogDetailQuery>()
            // Whether a trainer has a public page, asked by Scheduling before it links a refused
            // participant to one. The adapter that serves the page answers, so the two agree
            // (ADR 0208).
            .AddScoped<ITrainerPublicPageQuery, CatalogDetailQuery>()
            // What the development endpoint is made of; no other host route reaches it (ADR 0219).
            .AddSingleton<IGeneratedTrainerSource, GeneratedTrainerSource>()
            .AddScoped<IDevelopmentAccounts, DevelopmentAccounts>();
    }
}
