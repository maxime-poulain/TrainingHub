using TrainingHub.DDD.Catalog.Application.Services.DevelopmentServices;
using TrainingHub.Shared.Catalog.Api.Contracts.Development;
using TrainingHub.Shared.Api.Contracts.Auth;
using TrainingHub.Shared.Catalog.Api.Contracts.Catalog;
using TrainingHub.Shared.Catalog.Api.Contracts.Mappings;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainers;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainings;
using TrainingHub.Shared.Catalog.Application.Dtos.Trainer;
using TrainingHub.Shared.Catalog.Application.Dtos.Training;

namespace TrainingHub.DDD.Catalog.Api.Mappings;

/// <summary>
/// Turns the API's request contracts into the messages this stack's application services accept.
/// </summary>
/// <remarks>
/// It lives in the API project because it is the only place that knows both sides. The contracts
/// are shared with the CQRS host; what they are translated into is not, which is exactly why the
/// translation is per stack while the contract is not.
/// </remarks>
public static class HttpToApplicationMappings
{
    /// <summary>
    /// Builds the edition request for <c>ITrainerApplicationService.EditAsync</c>. The trainer
    /// being edited and the version the caller read are passed alongside, not inside: they come
    /// from the token and from <c>If-Match</c>, not from the body.
    /// </summary>
    public static TrainerEditionRequest ToApplicationRequest(this EditTrainerHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new TrainerEditionRequest
        {
            Firstname = request.Firstname,
            Lastname = request.Lastname,
            ContactEmail = request.ContactEmail,
            Bio = request.Bio
        };
    }

    /// <summary>
    /// Builds the creation request a member becoming a trainer hands to
    /// <c>ITrainerApplicationService.CreateAsync</c>.
    /// </summary>
    /// <remarks>
    /// The page that sends the request fills the contact address from the account's own, and the
    /// trainer can make it diverge later from their profile (ADR 0126).
    /// </remarks>
    /// <param name="request">What the trainer starts with.</param>
    /// <param name="userId">The account becoming a trainer.</param>
    public static TrainerCreationRequest ToApplicationRequest(this BecomeTrainerHttpRequest request, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new TrainerCreationRequest
        {
            Firstname = request.Firstname,
            Lastname = request.Lastname,
            ContactEmail = request.ContactEmail,
            UserId = userId
        };
    }

    /// <summary>
    /// Builds the creation request for <c>ITrainingApplicationService.CreateAsync</c>.
    /// </summary>
    public static TrainingCreationRequest ToApplicationRequest(this CreateTrainingHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new TrainingCreationRequest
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
    /// Builds the edition request for <c>ITrainingApplicationService.EditAsync</c>.
    /// </summary>
    public static TrainingEditionRequest ToApplicationRequest(this EditTrainingHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new TrainingEditionRequest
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
    /// Builds the request carrying a visitor's message to a trainer (ADR 0082).
    /// </summary>
    /// <remarks>
    /// The trainer comes from the route and everything else from the body, which is the whole of
    /// the privacy argument in one signature: a caller names who they are writing to, never where
    /// it goes.
    /// </remarks>
    public static TrainerContactRequest ToApplicationRequest(
        this ContactTrainerHttpRequest request,
        Guid trainerId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new TrainerContactRequest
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

    /// <summary>
    /// Builds what the development catalog is asked with.
    /// </summary>
    /// <param name="request">How many trainers to add.</param>
    public static DevelopmentCatalogGenerationRequest ToRequest(this GenerateDevelopmentCatalogHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new DevelopmentCatalogGenerationRequest { Trainers = request.Trainers };
    }
}
