using TrainingHub.Shared.Application.Accounts;
using System.Diagnostics.CodeAnalysis;
using System.Transactions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Catalog.Application.Photos;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Infrastructure.Development;
using TrainingHub.Shared.Catalog.Infrastructure.Photos;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;

// This project already has a namespace called Email — the SMTP adapter lives in it — so importing
// the value object beside it would make `Email` mean whichever using the compiler reached first.
// The alias names it once, and it names it the way the aggregate's own property does.
using ContactEmail = TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects.Email;

namespace TrainingHub.Shared.Catalog.Infrastructure.Extensions;

/// <summary>
/// Fills a development database with the written catalog while it holds few trainings — in
/// Development and never otherwise (ADR 0079, ADR 0229).
/// </summary>
/// <remarks>
/// An empty database proves nothing. The pagination works on one page, the search matches whatever
/// was typed into it, the facets show one subject, a trainer's profile holds a single training and
/// the administration lists three rows — every screen is correct and none of them is exercised.
/// This is what puts five hundred trainings behind them.
/// <para>
/// <b>Built by the domain, not around it.</b> Every trainer goes through <c>Trainer.Create</c>,
/// every training through <c>Training.CreateAsync</c> with the same four ports the application
/// layer resolves, every portrait through the sanitizer and the object store, and every state
/// change through the aggregate's own method. A seeder writing rows directly would produce data
/// the product could not have produced, which is the one thing a development dataset must never be
/// — it would pass every screen and hide exactly the defects it exists to reveal.
/// </para>
/// <para>
/// <b>Three gates.</b> Emitting the OpenAPI document loads a host for real, so the first gate is the
/// same one the administrator's seeder carries. The second is the environment. The third is the
/// database itself: one that holds <see cref="TargetTrainings"/> trainings is left alone, so only a
/// new or a small database is filled. No committed configuration names the seeding;
/// <see cref="EnabledConfigurationKey"/> set to <c>false</c> turns it off.
/// </para>
/// <para>
/// <b>Idempotent, and destructive of nothing.</b> The dataset names its accounts deterministically,
/// so a trainer whose username already exists is skipped whole — a completed run is a no-op, an
/// interrupted one resumes, and nothing already in the database is ever deleted or overwritten. The
/// price is that a half-written trainer, had the transaction not covered them, would be skipped
/// forever; the transaction is what makes that impossible. Two hosts may also seed one database at
/// once: the unique index on the username refuses the second, which skips that trainer.
/// </para>
/// <para>
/// <b>It runs before the outbox worker does.</b> Around a hundred and sixty welcome emails and
/// every search-index write are committed as facts and delivered once <c>app.Run()</c> starts the
/// worker, which drains them in batches. Their addresses end in <c>@traininghub.local</c> and belong
/// to nobody, so a real relay has no business receiving them. Without a relay they become poison
/// messages and light the readiness probe, which is the system behaving exactly as ADR 0033 says it
/// should.
/// </para>
/// </remarks>
public static class DevelopmentSeedExtensions
{
    /// <summary>
    /// The configuration key that turns the seeding off when it is <c>false</c>. Absent means on.
    /// </summary>
    /// <remarks>
    /// The integration suites set it, since their hosts run in Development over an empty database,
    /// and a developer whose relay delivers for real may set it too.
    /// </remarks>
    public const string EnabledConfigurationKey = "DevelopmentData:Enabled";

    /// <summary>
    /// How many trainings the database holds before the seeding stops running, and how many the
    /// written catalog places.
    /// </summary>
    public const int TargetTrainings = 500;

    /// <summary>
    /// The password every seeded account is created with.
    /// </summary>
    /// <remarks>
    /// A fixture in plain sight, whose whole safety is the environment gate: it opens accounts that
    /// exist only in a development database. It satisfies the password policy as written, twelve
    /// characters of anything (ADR 0156), and an architecture rule holds it to that.
    /// </remarks>
    [SuppressMessage("Security", "S2068:Credentials should not be hard-coded",
        Justification = "The word opens the accounts this seeder creates, in a development database only: IHostEnvironment.IsDevelopment() refuses every other host. It protects nothing, and the README states it for whoever signs in with it (ADR 0229).")]
    public const string SeededPassword = "traininghub-dev";

    /// <summary>
    /// In Development, creates the written catalog while the database holds fewer than
    /// <paramref name="target"/> trainings. Everywhere else, does nothing.
    /// </summary>
    /// <param name="app">The host whose services hold Identity, the repositories and the clock.</param>
    /// <param name="target">The number of trainings below which the catalog is seeded, and the number
    /// it places. A host leaves it at <see cref="TargetTrainings"/>; a test asks for fewer.</param>
    /// <param name="cancellationToken">Cancels the seeding.</param>
    /// <returns>A task that completes when the database holds the catalog.</returns>
    public static async Task EnsureDevelopmentCatalogAsync(
        this IHost app, int target = TargetTrainings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Emitting the OpenAPI document loads this host for real — see OpenApiDocumentGeneration.
        // Without this, generating a client would seed whatever database the configuration points at.
        if (OpenApiDocumentGeneration.IsInProgress())
        {
            return;
        }

        var environment = app.Services.GetRequiredService<IHostEnvironment>();
        if (!environment.IsDevelopment())
        {
            return;
        }

        var configuration = app.Services.GetRequiredService<IConfiguration>();
        if (configuration.GetValue<bool?>(EnabledConfigurationKey) == false)
        {
            return;
        }

        int held;
        using (var scope = app.Services.CreateScope())
        {
            held = await scope.ServiceProvider.GetRequiredService<TrainingContext>()
                .Trainings.CountAsync(cancellationToken);
        }

        if (held >= target)
        {
            return;
        }

        var logger = app.Services.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(DevelopmentSeedExtensions).FullName!);

        var anchor = app.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

        var dataset = DevelopmentDataset.Build(target, anchor);

        logger.LogInformation(
            "The database holds {Held} trainings, fewer than {Target}, so the development catalog is "
            + "seeded: {Trainers} trainers, those already present skipped. Set {Key} to false to turn "
            + "this off.",
            held,
            target,
            dataset.Count,
            EnabledConfigurationKey);

        var created = 0;

        foreach (var seed in dataset)
        {
            if (await CreateAsync(app, seed, logger, cancellationToken))
            {
                created++;
            }
        }

        logger.LogInformation(
            "The development catalog is seeded: {Created} trainers created, {Skipped} already there. "
            + "Every account signs in with the password the README names.",
            created,
            dataset.Count - created);
    }

    /// <summary>
    /// Creates one trainer with everything they own, or answers <see langword="false"/> when there
    /// was nothing to do or the creation could not be completed.
    /// </summary>
    /// <remarks>
    /// The username is asked about first and again when the insert is refused: another host seeding
    /// the same database may have committed this trainer in between, and the unique index is what
    /// settles it.
    /// </remarks>
    private static async Task<bool> CreateAsync(
        IHost app,
        SeededTrainer seed,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        // The idempotence, and the whole of it: the username is derived from the person's name, so
        // this is the same question on every run.
        if (await ExistsAsync(app, seed))
        {
            return false;
        }

        try
        {
            return await CreateNewAsync(app, seed, logger, cancellationToken);
        }
        catch (DbUpdateException)
        {
            if (!await ExistsAsync(app, seed))
            {
                throw;
            }

            return false;
        }
    }

    /// <summary>
    /// Whether the account of this trainer is already in the database.
    /// </summary>
    private static async Task<bool> ExistsAsync(IHost app, SeededTrainer seed)
    {
        using var scope = app.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>()
            .FindByNameAsync(seed.Username) is not null;
    }

    /// <summary>
    /// Creates the account, the trainer and the trainings of one person, in one transaction.
    /// </summary>
    /// <remarks>
    /// One scope per trainer, so the change tracker holds one person rather than a hundred and
    /// seventy, and one transaction per trainer, so an interrupted run leaves whole people behind
    /// rather than half of one (ADR 0040). The two contexts share a connection string, so the
    /// account and the aggregate commit together without a distributed transaction.
    /// </remarks>
    private static async Task<bool> CreateNewAsync(
        IHost app,
        SeededTrainer seed,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;

        var userManager = services.GetRequiredService<UserManager<IdentityUser<Guid>>>();

        using var transaction = new TransactionScope(
            TransactionScopeOption.Required,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted },
            TransactionScopeAsyncFlowOption.Enabled);

        // Confirmed at birth: a seeded trainer has no mailbox to click from, and a dataset of
        // five hundred unverifiable catalogs would hide exactly the screens it exists to fill
        // (ADR 0090).
        var user = new IdentityUser<Guid> { UserName = seed.Username, Email = seed.Email, EmailConfirmed = true };

        var account = await userManager.CreateAsync(user, SeededPassword);
        if (!account.Succeeded)
        {
            // Reported and skipped rather than thrown: one refused account is not a reason for a
            // host to refuse to start. The password is never written to the log.
            logger.LogWarning(
                "The seeded trainer '{Username}' could not be created: {Reasons}",
                seed.Username,
                string.Join(", ", account.Errors.Select(error => error.Description)));
            return false;
        }

        // The account's own name first, as a registration states it, and the trainer starting from
        // it (ADR 0126).
        await services.GetRequiredService<IAccountNameStore>()
            .SetAsync(user.Id, seed.Firstname, seed.Lastname, cancellationToken);

        var trainer = Trainer.Create(
            TrainerId.Generate(),
            UserId.Create(user.Id),
            Value(Name.Create(seed.Firstname, seed.Lastname)),
            Value(ContactEmail.Create(seed.Email)),
            Value(Bio.Create(seed.Bio)));

        services.GetRequiredService<ITrainerRepository>().Add(trainer);

        if (seed.PortraitHue is int hue)
        {
            await AttachPortraitAsync(services, trainer, hue, cancellationToken);
        }

        // Written before the first training rather than with it, because the verification port
        // reads the database: it joins the trainer's row to the account's EmailConfirmed, and a
        // trainer that exists only in the change tracker would answer unverified — refusing the
        // whole catalog this seeder exists to create (ADR 0090). Still inside the scope: a run
        // that fails later leaves no half-seeded trainer behind.
        await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);

        var scheduled = new List<(TrainingId Id, DateTime CreatedOnUtc)>(seed.Trainings.Count);

        foreach (var planned in seed.Trainings)
        {
            var training = await CreateTrainingAsync(services, trainer.Id, planned, cancellationToken);

            if (training is null)
            {
                logger.LogWarning(
                    "'{Title}' was refused for the seeded trainer '{Username}'.",
                    planned.Title,
                    seed.Username);
                continue;
            }

            scheduled.Add((training.Id, planned.CreatedOnUtc));
        }

        var unitOfWork = services.GetRequiredService<IUnitOfWork>();

        await unitOfWork.SaveChangesAsync(cancellationToken);

        await BackdateAsync(services, scheduled, cancellationToken);

        // Last, and the order is not a preference: a suspended trainer may publish nothing, so
        // suspending before the catalog exists would leave the person with an empty one (ADR 0050).
        if (seed.SuspensionReason is not null)
        {
            Applied(trainer.Suspend(Value(SuspensionReason.Create(seed.SuspensionReason))));
            services.GetRequiredService<ITrainerRepository>().Update(trainer);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        transaction.Complete();

        return true;
    }

    /// <summary>
    /// Creates one training and puts it in the state the dataset placed it in.
    /// </summary>
    /// <remarks>
    /// The four ports are resolved from the container rather than stubbed, so the seeded data is
    /// subject to the same uniqueness, capacity, standing and verification questions any caller
    /// would meet. The uniqueness and capacity questions read trainings the unit of work has not
    /// written yet — which is exactly why the dataset guarantees distinct titles per trainer
    /// rather than relying on the checker to notice. The verification question is the reason the
    /// trainer's own row is saved before this method first runs (ADR 0090).
    /// <para>
    /// A training is published on the instant the dataset dates it at, so its first publication and
    /// its creation agree, as they do for one a trainer publishes at once. An unfinished draft was
    /// never published and carries no such date (ADR 0226).
    /// </para>
    /// </remarks>
    private static async Task<Training?> CreateTrainingAsync(
        IServiceProvider services,
        TrainerId trainerId,
        SeededTraining planned,
        CancellationToken cancellationToken)
    {
        var title = Value(TrainingTitle.Create(planned.Title));
        var description = Written(planned.Description, TrainingDescription.Create);
        var prerequisites = Written(planned.Prerequisites, TrainingPrerequisites.Create);
        var acquiredSkills = Written(planned.AcquiredSkills, AcquiredSkills.Create);
        IReadOnlyCollection<Topic> topics = [.. planned.Topics.Select(Filed)];
        var price = Value(IndicativePrice.Create(planned.IndicativeAmountExcludingVat, planned.IndicativeVatRate));
        var titleChecker = services.GetRequiredService<IUniquenessTitleChecker>();
        var standing = services.GetRequiredService<ITrainerStanding>();
        var verification = services.GetRequiredService<ITrainerVerification>();

        var creationResult = planned.IsUnfinishedDraft
            ? await Training.CreateDraftAsync(
                TrainingId.Generate(),
                trainerId,
                title,
                description,
                prerequisites,
                acquiredSkills,
                topics,
                price,
                titleChecker,
                standing,
                verification,
                cancellationToken)
            : await Training.CreateAsync(
                TrainingId.Generate(),
                trainerId,
                title,
                description,
                prerequisites,
                acquiredSkills,
                topics,
                price,
                new DateTimeOffset(DateTime.SpecifyKind(planned.CreatedOnUtc, DateTimeKind.Utc)),
                titleChecker,
                services.GetRequiredService<ITrainingCounter>(),
                standing,
                verification,
                cancellationToken);

        return creationResult.Match<Training?>(
            training =>
            {
                if (planned.IsWithdrawnByOwner)
                {
                    Applied(training.Unpublish());
                }
                else if (planned.WithholdingReason is not null)
                {
                    Applied(training.Withhold(Value(WithholdingReason.Create(planned.WithholdingReason))));
                }

                services.GetRequiredService<ITrainingRepository>().Add(training);

                return training;
            },
            _ => null);
    }

    /// <summary>
    /// Draws a portrait, puts it through everything a real upload goes through, and attaches it.
    /// </summary>
    /// <remarks>
    /// The same three steps and the same order as the application service (ADR 0063): the bytes are
    /// vetted, then stripped, then described from what will actually be stored. Nothing here is a
    /// shortcut around the aggregate — a drawn portrait that failed the rules would fail them here
    /// too, which is the point of not writing the row directly.
    /// </remarks>
    private static async Task AttachPortraitAsync(
        IServiceProvider services, Trainer trainer, int hue, CancellationToken cancellationToken)
    {
        var drawn = DevelopmentPortraitDrawer.Draw(hue);

        var vetted = Value(TrainerPhoto.Vet(drawn, DevelopmentPortraitDrawer.ContentType));

        var sanitized = Value(services.GetRequiredService<IPhotoSanitizer>()
            .Sanitize(drawn, vetted));

        var photo = Value(TrainerPhoto.Create(
            sanitized.Content.Span,
            sanitized.ContentType,
            services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));

        await services.GetRequiredService<ITrainerPhotoStore>()
            .StoreAsync(trainer.Id, photo, sanitized.Content, cancellationToken);

        Applied(trainer.AttachPhoto(photo));
    }

    /// <summary>
    /// Moves each training's creation stamp back to the instant the dataset scheduled it at.
    /// </summary>
    /// <remarks>
    /// <b>The one write this seeder makes outside an aggregate, and the reason is worth stating.</b>
    /// <c>CreatedOn</c> is an audit column: the interceptor stamps it from the clock on insert and
    /// explicitly refuses to let an update touch it, so there is no path through the domain or
    /// through change tracking that could place a training in the past. Without this, five hundred
    /// trainings share one second, the catalog's newest-first page is decided entirely by the
    /// identifier tiebreaker (ADR 0071), and a reader learns nothing from the one sort a visitor
    /// actually uses.
    /// <para>
    /// A bulk update rather than a tracked one, for the same reason: it goes to the database
    /// directly, so the interceptor never sees it. It runs inside the trainer's own transaction and
    /// before <c>app.Run()</c> starts the outbox worker, so the search index copies the corrected
    /// value rather than the stamped one (ADR 0059).
    /// </para>
    /// </remarks>
    private static async Task BackdateAsync(
        IServiceProvider services,
        IReadOnlyList<(TrainingId Id, DateTime CreatedOnUtc)> scheduled,
        CancellationToken cancellationToken)
    {
        var context = services.GetRequiredService<TrainingContext>();

        foreach (var (id, createdOnUtc) in scheduled)
        {
            await context.Trainings
                .Where(training => training.Id == id)
                .ExecuteUpdateAsync(
                    set => set.SetProperty(training => training.CreatedOn, createdOnUtc),
                    cancellationToken);
        }
    }

    /// <summary>
    /// The topic that name stands for.
    /// </summary>
    /// <remarks>
    /// Total by contract rather than by hope: <c>DevelopmentCatalogTests</c> puts every name in the
    /// corpus through <c>TryFromName</c>, so a failure here means the corpus changed and the suite
    /// was not run.
    /// </remarks>
    private static Topic Filed(string name) =>
        Topic.TryFromName(name, out var topic)
            ? topic
            : throw new InvalidOperationException(
                $"The development corpus files a training under '{name}', which the domain does not admit.");

    /// <summary>
    /// The value a text makes, or none where a draft leaves it out.
    /// </summary>
    private static TValue? Written<TValue>(string? text, Func<string, Result<TValue>> create)
        where TValue : class =>
        text is null ? null : Value(create(text));

    /// <summary>
    /// The value a factory answered, or an exception naming what it refused.
    /// </summary>
    /// <remarks>
    /// The corpus is checked field by field against these same factories in a unit test that runs
    /// without a database, so reaching this throw means the suite was not run — not that a user
    /// typed something. That is why it is an exception rather than a skipped trainer: it is a defect
    /// in the corpus, and a seeder quietly working around one would hide it.
    /// </remarks>
    private static TValue Value<TValue>(Result<TValue> result) =>
        result.Match(
            value => value,
            errors => throw new InvalidOperationException(
                "The development corpus holds a value the domain refuses: " +
                string.Join("; ", errors.Select(error => error.ErrorMessage))));

    /// <summary>
    /// Insists on a change the corpus asks of an aggregate, or throws naming what refused it.
    /// </summary>
    /// <remarks>
    /// The reason <see cref="Value{TValue}"/> throws, applied to a behavior: each change is asked of
    /// an aggregate the seeder has just put in a state that allows it, so a refusal is a defect of
    /// the seeder, and going on to save would hide it. A behavior's answer is never dropped, here
    /// any more than in a use case (ADR 0130).
    /// </remarks>
    private static void Applied(Result result) =>
        result.Switch(
            () => { },
            errors => throw new InvalidOperationException(
                "The development corpus asks for a change the domain refuses: " +
                string.Join("; ", errors.Select(error => error.ErrorMessage))));
}
