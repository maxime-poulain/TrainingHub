using TrainingHub.Shared;
using TrainingHub.DDD.Catalog.Api.Mappings;
using TrainingHub.DDD.Catalog.Application.Services.TrainerServices;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Api.Contracts.Auth;
using TrainingHub.Shared.Api.Identity;
using Microsoft.AspNetCore.Identity;
using TrainingHub.Shared.Api.Controllers;
using Microsoft.Extensions.Localization;
using TrainingHub.Translations;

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
    IAccountNameStore accountNames,
    ITrainerIdentityQuery trainerIdentities,
    IIntegrationEventPublisher<IUnitOfWork> integrationEventPublisher,
    IUnitOfWork unitOfWork,
    IStringLocalizer<AccountResources> words,
    TimeProvider timeProvider,
    ITrainerApplicationService trainerApplicationService)
    : AuthControllerBase(
        userManager,
        signInManager,
        tokenService,
        passwordRecovery,
        emailVerification,
        accountLanguages,
        languages,
        accountNames,
        trainerIdentities,
        integrationEventPublisher,
        unitOfWork,
        words,
        timeProvider)
{
    /// <inheritdoc />
    /// <remarks>
    /// A creation answers the identifier of what it created and nothing more (ADR 0129), which is
    /// exactly what this step owes its caller.
    /// </remarks>
    protected override async Task<Result<Guid>> CreateTrainerAsync(
        BecomeTrainerHttpRequest request,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await trainerApplicationService.CreateAsync(request.ToApplicationRequest(userId), cancellationToken);

    /// <inheritdoc />
    protected override Task<Result> EraseTrainerAsync(CancellationToken cancellationToken = default) =>
        trainerApplicationService.EraseCurrentTrainerAsync(cancellationToken);
}
