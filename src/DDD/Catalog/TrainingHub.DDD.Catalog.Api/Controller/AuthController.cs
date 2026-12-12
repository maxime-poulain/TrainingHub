using TrainingHub.DDD.Catalog.Api.Mappings;
using TrainingHub.DDD.Catalog.Application.Services.TrainerServices;
using TrainingHub.Shared.Catalog.Application.Accounts;
using TrainingHub.Shared.Catalog.Application.IntegrationEvents;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Catalog.Api.Contracts.Auth;
using TrainingHub.Shared.Catalog.Api.Controllers;
using TrainingHub.Shared.Catalog.Api.Identity;
using Microsoft.AspNetCore.Identity;

namespace TrainingHub.DDD.Catalog.Api.Controller;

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
