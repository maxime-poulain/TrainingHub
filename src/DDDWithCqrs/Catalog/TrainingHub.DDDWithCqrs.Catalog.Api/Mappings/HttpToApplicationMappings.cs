using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Development.GenerateCatalog;
using TrainingHub.Shared.Catalog.Api.Contracts.Development;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Catalog.Contact;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Catalog.GetOffered;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Catalog.GetOfferedPortrait;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Catalog.GetTopics;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Catalog.GetTrainerPortrait;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Catalog.GetTrainerProfile;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Catalog.Search;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Outbox.GetPoisoned;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Outbox.Requeue;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainers.Create;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainers.Edit;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainers.GetByStatus;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainers.GetById;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainers.Reinstate;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainers.Suspend;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Create;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Delete;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Edit;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.GetByStatus;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.GetById;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.GetByCurrentTrainer;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Publish;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Release;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Transfer;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Unpublish;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Withhold;
using TrainingHub.Shared.Catalog.Api.Contracts.Administration;
using TrainingHub.Shared.Catalog.Api.Contracts.Catalog;
using TrainingHub.Shared.Api.Contracts.Auth;
using TrainingHub.Shared.Catalog.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainers;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainings;
using TrainingHub.Shared.Api.Contracts.Mappings;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.Mappings;

/// <summary>
/// Turns the API's request contracts into this stack's commands and queries.
/// </summary>
/// <remarks>
/// Every command a controller used to receive from model binding is now built here, from a
/// request contract plus whatever the route, the token and the headers supply. That is what
/// removes the two habits this refactoring set out to end: an application message deserialized
/// straight off the wire, and a controller assigning fields to it afterwards.
/// <para>
/// The queries taking nothing but a route value are mapped here too. The indirection is thin, but
/// it is what keeps <c>Application.Features</c> out of the controllers entirely — a boundary that
/// holds only where nothing crosses it.
/// </para>
/// </remarks>
public static class HttpToApplicationMappings
{
    /// <summary>
    /// Builds the command a member becoming a trainer dispatches to create the trainer.
    /// </summary>
    /// <remarks>
    /// The page that sends the request fills the contact address from the account's own, and the
    /// trainer can make it diverge later from their profile (ADR 0126).
    /// </remarks>
    /// <param name="request">What the trainer starts with.</param>
    /// <param name="userId">The account becoming a trainer.</param>
    public static CreateTrainerCommand ToCommand(this BecomeTrainerHttpRequest request, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new CreateTrainerCommand
        {
            Firstname = request.Firstname,
            Lastname = request.Lastname,
            ContactEmail = request.ContactEmail,
            UserId = userId
        };
    }

    /// <summary>
    /// Builds the command replacing a trainer's profile.
    /// </summary>
    /// <param name="request">What the caller sent in the body.</param>
    /// <param name="expectedVersion">The version read from the <c>If-Match</c> header.</param>
    public static EditCurrentTrainerCommand ToCommand(
        this EditTrainerHttpRequest request,
        byte[] expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new EditCurrentTrainerCommand
        {
            ExpectedVersion = expectedVersion,
            Firstname = request.Firstname,
            Lastname = request.Lastname,
            ContactEmail = request.ContactEmail,
            Bio = request.Bio
        };
    }

    /// <summary>
    /// Builds the command creating a training. The identifier the command generates is the one the
    /// controller publishes in <c>Location</c>.
    /// </summary>
    public static CreateTrainingCommand ToCommand(this CreateTrainingHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new CreateTrainingCommand
        {
            Title = request.Title,
            Topics = request.Topics,
            Description = request.Description,
            Prerequisites = request.Prerequisites,
            AcquiredSkills = request.AcquiredSkills,
            IndicativePrice = request.IndicativePrice.ToParts()
        };
    }

    /// <summary>
    /// Builds the command replacing a training.
    /// </summary>
    /// <param name="request">What the caller sent in the body.</param>
    /// <param name="trainingId">The training named in the route.</param>
    /// <param name="expectedVersion">The version read from the <c>If-Match</c> header.</param>
    public static EditTrainingCommand ToCommand(
        this EditTrainingHttpRequest request,
        Guid trainingId,
        byte[] expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new EditTrainingCommand
        {
            TrainingId = trainingId,
            ExpectedVersion = expectedVersion,
            Title = request.Title,
            Topics = request.Topics,
            Description = request.Description,
            Prerequisites = request.Prerequisites,
            AcquiredSkills = request.AcquiredSkills,
            IndicativePrice = request.IndicativePrice.ToParts()
        };
    }

    /// <summary>Builds the command deleting a training.</summary>
    public static DeleteTrainingCommand ToDeleteTrainingCommand(Guid trainingId) => new(trainingId);

    /// <summary>Builds the command handing a training over to another trainer (ADR 0036).</summary>
    public static TransferTrainingCommand ToCommand(this TransferTrainingHttpRequest request, Guid trainingId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new TransferTrainingCommand(trainingId, request.RecipientTrainerId);
    }

    /// <summary>Builds the command offering a withdrawn training to the public again (ADR 0050).</summary>
    public static PublishTrainingCommand ToPublishTrainingCommand(Guid trainingId) => new(trainingId);

    /// <summary>Builds the command withdrawing a training from public view (ADR 0050).</summary>
    public static UnpublishTrainingCommand ToUnpublishTrainingCommand(Guid trainingId) => new(trainingId);

    /// <summary>Builds the command placing a trainer under sanction (ADR 0052).</summary>
    public static SuspendTrainerCommand ToCommand(this SuspendTrainerHttpRequest request, Guid trainerId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new SuspendTrainerCommand(trainerId, request.Reason);
    }

    /// <summary>Builds the command lifting a trainer's sanction (ADR 0050).</summary>
    public static ReinstateTrainerCommand ToReinstateTrainerCommand(Guid trainerId) => new(trainerId);

    /// <summary>Builds the command taking a training out of public view (ADR 0052).</summary>
    public static WithholdTrainingCommand ToCommand(this WithholdTrainingHttpRequest request, Guid trainingId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new WithholdTrainingCommand(trainingId, request.Reason);
    }

    /// <summary>Builds the command lifting the interdiction on a withheld training (ADR 0052).</summary>
    public static ReleaseTrainingCommand ToReleaseTrainingCommand(Guid trainingId) => new(trainingId);

    /// <summary>Builds the query reading one page of trainers for the administration (ADR 0055).</summary>
    /// <remarks>
    /// Two bound objects become one message. The filter and the paging arrive as separate
    /// <c>[FromQuery]</c> contracts, because the page coordinates are the same everywhere and the
    /// criteria are this endpoint's own; joining them is the mapping's job, exactly as it is for a
    /// route identifier and a body.
    /// </remarks>
    public static GetTrainersByStatusQuery ToQuery(
        this AdministrationTrainerFilterHttpRequest? filter,
        PaginationHttpRequest? pagination) => new()
        {
            Status = filter?.Status,
            Search = filter?.Search,
            Paging = pagination.ToPageRequest()
        };

    /// <summary>Builds the query reading one page of trainings for the administration (ADR 0055).</summary>
    public static GetTrainingsByStatusQuery ToQuery(
        this AdministrationTrainingFilterHttpRequest? filter,
        PaginationHttpRequest? pagination) => new()
        {
            Status = filter?.Status,
            Search = filter?.Search,
            Paging = pagination.ToPageRequest()
        };

    /// <summary>Builds the query searching the public catalog (ADR 0059).</summary>
    /// <remarks>
    /// The same two-bound-objects-into-one-message shape as the administrative listings above, for
    /// the endpoint that has no status to carry: the index holds only what may be shown.
    /// </remarks>
    public static SearchCatalogQuery ToQuery(
        this CatalogSearchHttpRequest? search,
        PaginationHttpRequest? pagination) => new()
        {
            Term = search?.Term,
            Topics = search.ToTopics(),
            Order = search.ToOrder(),
            Paging = pagination.ToPageRequest()
        };

    /// <summary>Builds the query listing the catalog's facets (ADR 0069, ADR 0080).</summary>
    /// <remarks>
    /// It carries the term and not the shelves, because that is what the counts are read under:
    /// a facet answers what it would contribute to the search the visitor has typed.
    /// </remarks>
    public static GetCatalogTopicsByTermQuery ToGetCatalogTopicsByTermQuery(
        this CatalogFacetsHttpRequest? facets) => new() { Term = facets?.Term };

    /// <summary>Builds the command carrying a visitor's message to a trainer (ADR 0082).</summary>
    /// <remarks>
    /// The trainer comes from the route and everything else from the body, which is the whole of
    /// the privacy argument in one signature: a caller names who they are writing to, never where
    /// it goes.
    /// </remarks>
    public static ContactTrainerCommand ToCommand(this ContactTrainerHttpRequest request, Guid trainerId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new ContactTrainerCommand
        {
            TrainerId = trainerId,
            TrainingId = request.TrainingId,
            SenderFirstname = request.SenderFirstname,
            SenderLastname = request.SenderLastname,
            SenderEmailAddress = request.SenderEmailAddress,
            Message = request.Message,
            LooksAutomated = request.LooksAutomated()
        };
    }

    /// <summary>Builds the query reading one offered training in full (ADR 0062).</summary>
    /// <remarks>
    /// No bound object at all: the only thing this endpoint carries is the identifier the route
    /// names, and a visitor has nothing else to say.
    /// </remarks>
    public static GetOfferedTrainingByIdQuery ToGetOfferedTrainingByIdQuery(Guid trainingId) => new(trainingId);

    /// <summary>Builds the query reading the portrait behind an offered training (ADR 0063).</summary>
    /// <remarks>
    /// Both identifiers come from the route and neither names a person: the training is what the
    /// visitor followed, and the photo is what makes the answer cacheable forever.
    /// </remarks>
    public static GetOfferedPortraitByPhotoIdQuery ToGetOfferedPortraitByPhotoIdQuery(Guid trainingId, Guid photoId) =>
        new(trainingId, photoId);

    /// <summary>Builds the query reading one offering trainer's public profile (ADR 0070).</summary>
    /// <remarks>
    /// No bound object at all: the only thing this endpoint carries is the identifier the route
    /// names, and a visitor has nothing else to say.
    /// </remarks>
    public static GetTrainerProfileByTrainerIdQuery ToGetTrainerProfileByTrainerIdQuery(Guid trainerId) => new(trainerId);

    /// <summary>Builds the query reading an offering trainer's portrait (ADR 0070).</summary>
    /// <remarks>
    /// Both identifiers come from the route: the trainer names the page the visitor is on, and the
    /// photo is what makes the answer cacheable forever.
    /// </remarks>
    public static GetTrainerPortraitByPhotoIdQuery ToGetTrainerPortraitByPhotoIdQuery(Guid trainerId, Guid photoId) =>
        new(trainerId, photoId);

    /// <summary>Builds the query reading one page of the outbox's poison (ADR 0061).</summary>
    /// <remarks>
    /// One bound object rather than two, because this listing has no criteria of its own: what is
    /// poison is settled by the configured retry budget, not by anything a caller may ask for.
    /// </remarks>
    public static GetPoisonedMessagesQuery ToPoisonedMessagesQuery(PaginationHttpRequest? pagination) => new()
    {
        Paging = pagination.ToPageRequest()
    };

    /// <summary>Builds the command handing one poison message back to the worker (ADR 0061).</summary>
    public static RequeueOutboxMessageCommand ToRequeueOutboxMessageCommand(Guid messageId) => new(messageId);

    /// <summary>Builds the query reading one trainer.</summary>
    public static GetTrainerByIdQuery ToGetTrainerByIdQuery(Guid trainerId) => new(trainerId);

    /// <summary>Builds the query reading one training.</summary>
    public static GetTrainingByIdQuery ToGetTrainingByIdQuery(Guid trainingId) => new(trainingId);

    /// <summary>Builds the query reading one page of the calling trainer's own trainings.</summary>
    /// <remarks>
    /// Paging and nothing else. Whose trainings these are is not the boundary's business: the
    /// handler resolves it from the authenticated caller, so this mapping has no identity to carry
    /// and no way to carry the wrong one. The paging translation itself is the shared
    /// <c>ToPageRequest</c>, so this host and the layered one cannot disagree on a default.
    /// </remarks>
    public static GetTrainingsByCurrentTrainerQuery ToGetTrainingsByCurrentTrainerQuery(this PaginationHttpRequest pagination)
        => new() { Paging = pagination.ToPageRequest() };

    /// <summary>
    /// Builds what the development catalog is asked with.
    /// </summary>
    /// <param name="request">How many trainers to add.</param>
    public static GenerateDevelopmentCatalogCommand ToCommand(this GenerateDevelopmentCatalogHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new GenerateDevelopmentCatalogCommand { Trainers = request.Trainers };
    }
}
