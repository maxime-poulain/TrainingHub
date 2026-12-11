using Microsoft.AspNetCore.Identity;
using TrainingHub.DDD.TrainingCatalog.Api.Mappings;
using TrainingHub.DDD.TrainingCatalog.Application.Services.TrainerServices;
using TrainingHub.Shared.Api.Contracts.Auth;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Identity;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.TrainingCatalog.Application.Accounts;
using TrainingHub.Shared.TrainingCatalog.Application.IntegrationEvents;

namespace TrainingHub.DDD.TrainingCatalog.Api.Controller;

/// <summary>
/// Account endpoints of the DDD stack. The registration, login, recovery and erasure flows
/// live in <see cref="AuthControllerBase"/>; this controller only supplies how the trainer is
/// created and erased, through the trainer application service.
/// </summary>
public sealed class AuthController(
    UserManager<IdentityUser<Guid>> userManager,
    SignInManager<IdentityUser<Guid>> signInManager,
    ITokenService tokenService,
    IPasswordRecoveryService passwordRecovery,
    IEmailVerificationService emailVerification,
    IAccountLanguageStore accountLanguages,
    IAccountLanguageQuery languages,
    IIntegrationEventPublisher integrationEventPublisher,
    ITrainerApplicationService trainerApplicationService)
    : AuthControllerBase(
        userManager,
        signInManager,
        tokenService,
        passwordRecovery,
        emailVerification,
        accountLanguages,
        languages,
        integrationEventPublisher)
{
    /// <inheritdoc />
    /// <remarks>
    /// The application service answers with the trainer it created, so its identifier is read off
    /// that read model rather than generated here.
    /// </remarks>
    protected override async Task<Result<Guid>> CreateTrainerAsync(
        RegisterHttpRequest request,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var creationResult = await trainerApplicationService.CreateAsync(
            request.ToApplicationRequest(userId), cancellationToken);

        return creationResult.Match<Result<Guid>>(
            trainer => Result<Guid>.Success(trainer.Id),
            Result<Guid>.Failure);
    }

    /// <inheritdoc />
    protected override Task<Result> EraseTrainerAsync(CancellationToken cancellationToken = default) =>
        trainerApplicationService.EraseCurrentTrainerAsync(cancellationToken);
}
