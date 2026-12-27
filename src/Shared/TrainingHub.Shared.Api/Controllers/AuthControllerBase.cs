using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Transactions;
using TrainingHub.Shared.Api.Contracts.Auth;
using TrainingHub.Shared.Api.Identity;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Api.Extensions;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Translations;

namespace TrainingHub.Shared.Api.Controllers;

/// <summary>
/// Shared implementation of the account endpoints (registration, login, password recovery, the
/// member's own account, becoming a trainer and erasure). The whole flow is identical in both stacks
/// except for how a trainer is created or erased, which each host supplies through
/// <see cref="CreateTrainerAsync"/> and <see cref="EraseTrainerAsync"/> (ADR 0126).
/// </summary>
[ApiController]
[Route("[controller]")]
public abstract class AuthControllerBase(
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
    TimeProvider timeProvider) : ControllerBase
{
    /// <summary>
    /// Creates the trainer of a member who chose to offer trainings, and reports its identifier
    /// (ADR 0126). The trainer and the facts it raises are saved together, through the unit of work.
    /// </summary>
    /// <remarks>
    /// The identifier is what makes the registration a <c>201</c> rather than a <c>204</c>: it is
    /// the address published in <c>Location</c>. Each stack knows it by a different route — the
    /// layered one reads it off the created aggregate, the CQRS one generates it into the command
    /// before dispatching — so the base class asks for it rather than deriving it.
    /// </remarks>
    /// <param name="request">The public name and the contact address the trainer starts with.</param>
    /// <param name="userId">The account becoming a trainer.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    [NonAction]
    protected abstract Task<Result<Guid>> CreateTrainerAsync(
        BecomeTrainerHttpRequest request,
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Erases the calling trainer — the aggregate, and through the cascade its trainings — and
    /// saves. Called only when the caller is somebody's trainer (ADR 0126). Runs inside the erasure
    /// transaction: the save also flushes the account fact the base staged, and a failure result
    /// rolls everything back (ADR 0085).
    /// </summary>
    /// <remarks>
    /// Registration's seam, mirrored: the base owns the transaction and the Identity half, each
    /// host supplies the trainer half in its own style. Nothing is reported back — the CQRS
    /// command answers a bare <c>Result</c>, and there is deliberately nothing to read after an
    /// erasure.
    /// </remarks>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    [NonAction]
    protected abstract Task<Result> EraseTrainerAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a member's account: the credentials, the holder's name and the language of the
    /// request (ADR 0126).
    /// </summary>
    /// <param name="request">The registration request.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A 201 Created response carrying the account's identifier, and a <c>Location</c> at
    /// <c>/Auth/me</c>.
    /// A 409 Conflict response when the username or the email address is already taken.
    /// A 400 Bad Request response on any other failure.
    /// Both failures are problem documents keyed by field, like every other validation failure
    /// this API publishes.
    /// </returns>
    /// <remarks>
    /// <para>
    /// A registration creates something, so it answers <c>201</c> and says where: the account, at
    /// the one address it has. It no longer creates a trainer — offering trainings is a choice a
    /// member makes afterwards, through <see cref="BecomeTrainer"/> (ADR 0126). The account, its
    /// language, its name and the invitation to prove its address still commit together, across
    /// the Identity store and the outbox, which is what the transaction scope is for (ADR 0040).
    /// </para>
    /// <para>
    /// The address requires a token the registration response does not hand out. That is not a
    /// reason to withhold it: <c>Location</c> identifies the resource created, it does not promise
    /// the caller is authorized to read it, and the caller is one <c>POST /Auth/login</c> away.
    /// </para>
    /// <para>
    /// A username or email already in use is a <c>409</c>, not a <c>400</c>: the request is
    /// well-formed and the caller can act on it — by choosing another — which is exactly the
    /// distinction this API already draws for a duplicate training title. Everything else Identity
    /// rejects (password policy, malformed email, illegal characters in a username) stays a
    /// <c>400</c>.
    /// </para>
    /// </remarks>
    [AllowAnonymous]
    [HttpPost("register")]
    [ProducesResponseType(typeof(Guid), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register([FromBody] RegisterHttpRequest request, CancellationToken cancellationToken = default)
    {
        using var transactionScope = new TransactionScope(TransactionScopeOption.Required,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted },
            TransactionScopeAsyncFlowOption.Enabled);

        if (request.Password != request.ConfirmPassword)
        {
            return ValidationFailure(
                StatusCodes.Status400BadRequest,
                new Dictionary<string, string[]>
                {
                    [nameof(RegisterHttpRequest.ConfirmPassword)] =
                        [words["PasswordConfirmationMismatch"]]
                });
        }

        var user = new IdentityUser<Guid> { UserName = request.Username, Email = request.Email, };

        var result = await userManager.CreateAsync(user, request.Password);

        if (!result.Succeeded)
        {
            return IdentityRejection(result.Errors);
        }

        // The first thing the account states about itself, and the one ADR 0091 turns into every
        // email it will ever receive: the culture ADR 0088 resolved for this request. Written
        // inside the same scope as everything else here, so a registration that rolls back leaves
        // no preference for an account that does not exist.
        await accountLanguages.SetAsync(user.Id, CultureInfo.CurrentUICulture.Name, cancellationToken);

        // The person behind the account, whatever else it becomes: a member who offers nothing
        // still has a name to be known by (ADR 0126).
        await accountNames.SetAsync(user.Id, request.Firstname.Trim(), request.Lastname.Trim(), cancellationToken);

        // Staged, not sent, like the erasure's fact: the row rides the save that follows, so the
        // invitation to prove the address exists exactly when the account does — a rolled-back
        // registration mails nobody (ADR 0090). It carries no culture: the mint reads the
        // preference just written, beside the address it is proving (ADR 0091).
        await integrationEventPublisher.PublishAsync(
            new EmailVerificationRequestedIntegrationEvent(user.Id),
            cancellationToken);

        // A member's account: the save carries the invitation staged above, and the scope makes it
        // and the account one commit across the two stores (ADR 0040, ADR 0126).
        await unitOfWork.SaveChangesAsync(cancellationToken);
        transactionScope.Complete();

        return CreatedAtAction(nameof(GetCurrentAccount), routeValues: null, value: user.Id);
    }

    /// <summary>
    /// Makes the calling member a trainer: creates their trainer and answers a token that says so.
    /// </summary>
    /// <param name="request">The public name and the contact address the trainer starts with.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A 201 Created response at <c>/Trainer/me</c>, carrying the new trainer's identifier and a
    /// fresh token that names it.
    /// A 400 Bad Request response when the trainer's own rules refuse the name or the address.
    /// A 401 Unauthorized response when the token outlived its account.
    /// A 409 Conflict response when the account already offers trainings.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The one door through which a trainer comes into being, since a registration opens a
    /// member's account alone (ADR 0126). Asked of the store rather than of the token, so a member
    /// who became a trainer in another tab is answered <c>409</c> rather than handed a second
    /// trainer.
    /// </para>
    /// <para>
    /// The token is answered because the caller's authority just changed: the one they hold names
    /// no trainer, and the trainer surface reads nothing else. Handing a new one back is what lets
    /// the session follow without asking for the password again; it is minted exactly as signing
    /// in mints one, with the lifetime signing in gives.
    /// </para>
    /// </remarks>
    [Authorize(Policy = MemberPolicy.Name)]
    [HttpPost("become-trainer")]
    [ProducesResponseType(typeof(BecomeTrainerHttpResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> BecomeTrainer(
        [FromBody] BecomeTrainerHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await userManager.GetUserAsync(User);

        if (user is null)
        {
            // A live token over an account that no longer exists, as the resend answers it.
            return Unauthorized();
        }

        if (await trainerIdentities.GetByUserIdAsync(user.Id, cancellationToken) is not null)
        {
            return AlreadyATrainer();
        }

        Result<Guid> creationResult;
        try
        {
            creationResult = await CreateTrainerAsync(request, user.Id, cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // Another request made this account a trainer between the check above and this save;
            // the unique index on the account is the authoritative guard, and losing the race is
            // the same answer as losing the check.
            return AlreadyATrainer();
        }

        return await creationResult.MatchAsync<IActionResult>(
            async trainerId =>
            {
                var token = await tokenService.GenerateTokenAsync(
                    user, await userManager.GetRolesAsync(user), cancellationToken);

                // The action lives on the other controller of whichever host is running, which is
                // why it is named by string. Both hosts publish it at Trainer/me, and an
                // integration test on each asserts this header — so a rename that would leave
                // Location pointing nowhere fails the suite rather than the caller.
                return CreatedAtAction(
                    actionName: "GetCurrent",
                    controllerName: "Trainer",
                    routeValues: null,
                    value: new BecomeTrainerHttpResponse { TrainerId = trainerId, Token = token });
            },
            // Trainer creation fails on the domain's own rules, which carry this API's error codes,
            // so they leave through the one place a business failure becomes a body.
            errors => ValueTask.FromResult<IActionResult>(this.Problem(StatusCodes.Status400BadRequest, errors)));
    }

    /// <summary>
    /// Answers a set of Identity failures at the status code they deserve, in the shape every
    /// other validation failure in this API uses.
    /// </summary>
    /// <remarks>
    /// A taken username or email is the one failure here that is not about the request being
    /// wrong — it is about the world having changed — so it gets the status this API already
    /// reserves for that, 409. Identity reports every rule it broke at once, so a request that is
    /// both a duplicate and an illegal password answers 409: the conflict is the part the caller
    /// cannot discover by re-reading their own request, and the whole list travels in the body
    /// either way.
    /// <para>
    /// The body is a <see cref="ValidationProblemDetails"/> keyed by the field at fault, which is
    /// what <c>[ApiController]</c> produces for a data annotation and what
    /// <c>ValidationExceptionHandler</c> produces for FluentValidation. It used to be a bare
    /// <c>IdentityError</c> array — the shape ADR 0004 removed from forty other places, surviving
    /// here because these two endpoints were written before that decision and never revisited.
    /// Identity's codes are names with no numeric value, so mapping them onto a field is the
    /// honest translation; inventing numbers to fit <c>domainErrors</c> would not be.
    /// </para>
    /// </remarks>
    private ActionResult IdentityRejection(IEnumerable<IdentityError> errors)
    {
        var rejections = errors.ToList();

        var isTaken = rejections.Any(error =>
            error.Code is nameof(IdentityErrorDescriber.DuplicateUserName)
                       or nameof(IdentityErrorDescriber.DuplicateEmail));

        var failures = rejections
            .GroupBy(FieldAtFault)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());

        return ValidationFailure(
            isTaken ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest,
            failures);
    }

    /// <summary>
    /// Which field of the registration request an Identity failure is about.
    /// </summary>
    /// <remarks>
    /// The empty key is the convention <c>ModelState</c> uses for a failure that belongs to the
    /// request as a whole rather than to one of its fields, so a code this method does not know
    /// still arrives somewhere a client can render.
    /// </remarks>
    private static string FieldAtFault(IdentityError error) => error.Code switch
    {
        nameof(IdentityErrorDescriber.DuplicateUserName) or
            nameof(IdentityErrorDescriber.InvalidUserName) => nameof(RegisterHttpRequest.Username),
        nameof(IdentityErrorDescriber.DuplicateEmail) or
            nameof(IdentityErrorDescriber.InvalidEmail) => nameof(RegisterHttpRequest.Email),
        _ when error.Code.StartsWith("Password", StringComparison.Ordinal) =>
            nameof(RegisterHttpRequest.Password),
        _ => string.Empty
    };

    /// <summary>
    /// Builds a problem document keyed by field, at the given status.
    /// </summary>
    /// <remarks>
    /// <see cref="ObjectResult"/> with the media type stated rather than
    /// <c>BadRequest(object)</c>, so the response carries
    /// <c>application/problem+json</c> like every other error this API sends.
    /// </remarks>
    private ActionResult ValidationFailure(int statusCode, IDictionary<string, string[]> failures)
    {
        var problem = new ValidationProblemDetails(failures)
        {
            Status = statusCode,
            Instance = Request.Path
        };

        return new ObjectResult(problem)
        {
            StatusCode = statusCode,
            ContentTypes = { "application/problem+json" }
        };
    }

    /// <summary>
    /// Authenticates a user and generates a JWT token if the credentials are valid.
    /// </summary>
    /// <param name="request">The login request containing username and password.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A 200 OK response with the generated JWT token if authentication is successful.
    /// A 401 Unauthorized problem document if authentication fails.
    /// </returns>
    /// <remarks>
    /// The 401 used to be <c>Unauthorized("Invalid username or password.")</c>, which serializes to
    /// a bare JSON string — quotes included, no status, no member to read. ADR 0004 lists that
    /// exact shape as the worst of the four it removed, and then left it standing on the first
    /// call any client makes. The sentence is unchanged; only its wrapping is.
    /// </remarks>
    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType<LoginHttpResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginHttpRequest request, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByNameAsync(request.Username);
        if (user == null)
        {
            return InvalidCredentials();
        }

        // CheckPasswordSignInAsync enforces the lockout policy configured on
        // Identity: it increments the failed-access count, locks the account
        // at the threshold, rejects a locked-out account and resets the count
        // on success. The response stays identical for a wrong password and a
        // locked-out account so callers get no oracle about account state.
        var signInResult = await signInManager.CheckPasswordSignInAsync(
            user, request.Password, lockoutOnFailure: true);
        if (!signInResult.Succeeded)
        {
            return InvalidCredentials();
        }

        var roles = await userManager.GetRolesAsync(user);
        var token = await tokenService.GenerateTokenAsync(user, roles, cancellationToken);
        return Ok(new LoginHttpResponse() { Token = token });
    }

    /// <summary>
    /// Takes a password-reset request for an address, and answers the same way whether or not an
    /// account listens there.
    /// </summary>
    /// <param name="request">The request carrying the address to recover.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A 202 Accepted response with no body, always: the request was recorded, and whatever
    /// happens next happens by email.
    /// A 400 Bad Request response only for a body the contract itself refuses.
    /// </returns>
    /// <remarks>
    /// The <c>202</c> is literal — nothing is done yet. One outbox row is committed, and the
    /// delivery worker later looks the address up, mints the credential and sends the link
    /// (ADR 0084). Because the lookup is not on this path, a known and an unknown address cost
    /// the same work and answer the same status in the same time: this endpoint holds the
    /// discipline sign-in already holds, rather than joining registration on the other side of
    /// it.
    /// </remarks>
    [AllowAnonymous]
    [HttpPost("forgot-password")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        await passwordRecovery.RequestAsync(request.Email, cancellationToken);

        return Accepted();
    }

    /// <summary>
    /// Redeems an emailed reset link against a new password.
    /// </summary>
    /// <param name="request">The address, the token the link carried, and the new password twice.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A 204 No Content response when the password was changed — the link is spent.
    /// A 400 Bad Request response, keyed by field: one fixed sentence on <c>Token</c> for every
    /// way a link can be dead, or Identity's own words on <c>Password</c> when the link was fine
    /// and the password was not.
    /// </returns>
    /// <remarks>
    /// The failures are deliberately unequal in detail. A dead link answers one sentence whatever
    /// killed it — unknown address, wrong token, expired, spent, superseded, lost race — because
    /// naming the difference would name which addresses have accounts (ADR 0084). A refused
    /// password is explained in full, because only the caller holding a live link — the account's
    /// owner — can ever reach that refusal, and their link survives it.
    /// </remarks>
    [AllowAnonymous]
    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [SuppressMessage("Style", "IDE0072:Add missing cases to switch expression",
        Justification = "The switch names all three cases of PasswordResetOutcome, a closed record, and the compiler holds it to that: a fourth case is CS8509 until this switch answers it. IDE0072 in the .NET 11.0.100 SDK does not yet read closed hierarchies and asks for a discard, which would turn that compile-time check back into a silent default. IDE0079 reports this suppression the day the analyzer learns (ADR 0101).")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Password != request.ConfirmPassword)
        {
            return ValidationFailure(
                StatusCodes.Status400BadRequest,
                new Dictionary<string, string[]>
                {
                    [nameof(ResetPasswordHttpRequest.ConfirmPassword)] =
                        [words["PasswordConfirmationMismatch"]]
                });
        }

        var outcome = await passwordRecovery.ResetAsync(
            request.Email, request.Token, request.Password, cancellationToken);

        return outcome switch
        {
            PasswordResetOutcome.Succeeded => NoContent(),
            PasswordResetOutcome.PasswordRefused refused => IdentityRejection(refused.Errors),
            PasswordResetOutcome.LinkRefused => RefusedLink()
        };
    }

    /// <summary>
    /// Redeems an emailed verification link, proving the address the account registered with.
    /// </summary>
    /// <param name="request">The token the link carried, and nothing else.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A 204 No Content response when the address is proven — the link is spent.
    /// A 400 Bad Request response keyed on <c>Token</c>, one fixed sentence for every way a link
    /// can be dead.
    /// </returns>
    /// <remarks>
    /// Anonymous, because the click is the proof: the visitor arriving from their inbox holds no
    /// session, and asking them to sign in before proving their address would put the wrong gate
    /// in front of the right door (ADR 0090). The failure detail is one sentence whatever killed
    /// the link — unknown, superseded, spent, or an account that left — for the reset flow's
    /// reason: naming the difference would name account state to whoever holds a stray link
    /// (ADR 0084).
    /// </remarks>
    [AllowAnonymous]
    [HttpPost("verify-email")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> VerifyEmail(
        [FromBody] VerifyEmailHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        return await emailVerification.VerifyAsync(request.Token, cancellationToken)
            ? NoContent()
            : RefusedVerificationLink();
    }

    /// <summary>
    /// Asks for the verification email to be sent again, to the calling account's own address.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A 202 Accepted response with no body, always — even for an account that is already
    /// verified: the request was recorded, and whatever happens next happens by email.
    /// A 429 Too Many Requests response, bare, when the account's window is spent.
    /// </returns>
    /// <remarks>
    /// Behind the member policy rather than the active-trainer policy, deliberately: every account
    /// has an address to prove, whether or not it offers trainings (ADR 0126), and proving it
    /// grants nothing a suspension withholds, so this is the second write a suspended trainer
    /// keeps, beside leaving (ADR 0085, ADR 0090). The <c>202</c> is literal and constant
    /// for the recovery request's reason — the mint happens in the delivery worker, where an
    /// account already verified is absorbed in silence, so this path answers the same way every
    /// time. The window is per account, and one permit is one revocation of the earlier link,
    /// which is why it exists at all (see <see cref="VerificationRateLimiting"/>).
    /// </remarks>
    [Authorize(Policy = MemberPolicy.Name)]
    [EnableRateLimiting(VerificationRateLimiting.PolicyName)]
    [HttpPost("resend-verification")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ResendVerification(CancellationToken cancellationToken = default)
    {
        var user = await userManager.GetUserAsync(User);

        if (user is null)
        {
            // A live token over an account that no longer exists. The session is over, and a
            // body would have nothing true to say.
            return Unauthorized();
        }

        await emailVerification.RequestAsync(user.Id, cancellationToken);

        return Accepted();
    }

    /// <summary>
    /// Records the language the calling account wants to be written to in.
    /// </summary>
    /// <param name="request">The language, as a neutral culture code.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A 204 No Content response: the preference is recorded and there is nothing to read back.
    /// </returns>
    /// <remarks>
    /// Guarded by the account policy rather than the member policy: every signed-in account is
    /// written to in some language, an administrator's included, who is alerted when a postponed
    /// occurrence stays without a date (ADR 0197, ADR 0206). Choosing one grants nothing a
    /// suspension withholds, and a suspended trainer still receives the notice telling them so, in
    /// whatever language they last asked for (ADR 0085, ADR 0091).
    /// <para>
    /// A <c>PUT</c> because it is idempotent and the account holds exactly one preference:
    /// sending the same language twice leaves the same single row, which is what the primary key
    /// already guarantees. The language selector calls it beside the culture cookie, so a visitor
    /// who is signed in changes both in one gesture and a visitor who is not changes the cookie
    /// alone.
    /// </para>
    /// </remarks>
    [Authorize(Policy = AccountPolicy.Name)]
    [HttpPut("language")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> SetLanguage(
        [FromBody] SetAccountLanguageHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await userManager.GetUserAsync(User);

        if (user is null)
        {
            // A live token over an account that no longer exists, as the resend answers it.
            return Unauthorized();
        }

        await accountLanguages.SetAsync(user.Id, request.Language, cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Changes the calling account's password, against its current one: a member's, or an
    /// administrator's.
    /// </summary>
    /// <param name="request">The current password, and the new one typed twice.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A 204 No Content response when the password changed.
    /// A 400 Bad Request response keyed on <c>ConfirmNewPassword</c> when the two new passwords
    /// differ, on <c>CurrentPassword</c> when the current one is wrong or the account is locked
    /// out, or on <c>NewPassword</c> when Identity refuses the new one.
    /// A 401 Unauthorized response when the caller presents no live session, or one whose account
    /// no longer exists.
    /// </returns>
    /// <remarks>
    /// Guarded by the account policy rather than the member policy: every signed-in account may
    /// change its password, an administrator's included, and a suspension takes away nothing an
    /// account does to itself (ADR 0157, ADR 0160). The current
    /// password is asked as sign-in asks it, so a wrong one counts toward the lockout and a stolen
    /// session cannot guess it (ADR 0156). The change and the alarm commit together, the reset's
    /// shape (ADR 0084): the owner is told at their own address, in their own language, that the
    /// password changed, whoever changed it (ADR 0159). Tokens already issued survive until they
    /// expire, the residual ADR 0084 accepted for stateless tokens.
    /// </remarks>
    [Authorize(Policy = AccountPolicy.Name)]
    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.GetUserAsync(User);

        if (user is null)
        {
            return Unauthorized();
        }

        if (request.NewPassword != request.ConfirmNewPassword)
        {
            return ValidationFailure(
                StatusCodes.Status400BadRequest,
                new Dictionary<string, string[]>
                {
                    [nameof(ChangePasswordHttpRequest.ConfirmNewPassword)] = [words["PasswordConfirmationMismatch"]]
                });
        }

        var passwordResult = await signInManager.CheckPasswordSignInAsync(
            user, request.CurrentPassword, lockoutOnFailure: true);

        if (!passwordResult.Succeeded)
        {
            return ValidationFailure(
                StatusCodes.Status400BadRequest,
                new Dictionary<string, string[]>
                {
                    [nameof(ChangePasswordHttpRequest.CurrentPassword)] = [words["IncorrectPassword"]]
                });
        }

        using var transactionScope = new TransactionScope(TransactionScopeOption.Required,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted },
            TransactionScopeAsyncFlowOption.Enabled);

        var changeResult = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);

        if (!changeResult.Succeeded)
        {
            return ValidationFailure(
                StatusCodes.Status400BadRequest,
                new Dictionary<string, string[]>
                {
                    [nameof(ChangePasswordHttpRequest.NewPassword)] =
                        [.. changeResult.Errors.Select(error => error.Description)]
                });
        }

        // Every account holds an address, an administrator's included: Identity requires a unique
        // one, so the alarm always has somewhere to ring.
        var language = await languages.ByUserIdAsync(user.Id, cancellationToken);

        await integrationEventPublisher.PublishAsync(
            new PasswordChangedIntegrationEvent(user.Id, user.Email!, user.UserName!, language),
            cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        transactionScope.Complete();

        return NoContent();
    }

    /// <summary>
    /// Erases the calling member's account: the Identity account and, when they are somebody's
    /// trainer, the trainer and their trainings — everything, in one transaction, against the
    /// caller's own password.
    /// </summary>
    /// <param name="request">The request carrying the caller's current password.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A 204 No Content response when the account is gone — there is nothing left to address.
    /// A 400 Bad Request response keyed on <c>Password</c> when the password is wrong, or
    /// carrying the domain's own refusal when the trainer could not be erased.
    /// A 401 Unauthorized response when the caller presents no live session, or one whose
    /// account no longer exists.
    /// 409 Conflict when the trainer or a training changes during erasure.
    /// </returns>
    /// <remarks>
    /// Guarded by the member policy rather than the active standing, deliberately: every member may
    /// leave (ADR 0126), and a suspended trainer keeps this one write, because the right to leave
    /// outlives the sanction (ADR 0085, amending ADR 0053). An administrator is refused here — that
    /// account was provisioned by hand and leaves by hand (ADR 0051).
    /// <para>
    /// The password is checked before anything opens, because a session is not proof of intent:
    /// an access token outlives an unlocked device by up to sixty minutes, and this is the one
    /// action nobody can undo. Wrong answers are field-keyed rather than generic — the caller is
    /// already authenticated as this account's holder, so there is nothing to enumerate.
    /// </para>
    /// <para>
    /// The transaction is registration's mirror (ADR 0040): the account fact is staged first —
    /// carrying the address and username the farewell will need, because at delivery time this
    /// row no longer exists — then the host-supplied trainer half stages, cascades and saves,
    /// flushing the fact with it, or for a member the fact is saved alone; then the account row goes, and the reset credential follows it
    /// by foreign key (ADR 0084). Either everything is gone or nothing is.
    /// </para>
    /// </remarks>
    [Authorize(Policy = MemberPolicy.Name)]
    [HttpPost("erase-account")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> EraseAccount(
        [FromBody] EraseAccountHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.GetUserAsync(User);

        if (user is null)
        {
            // A live token over an account that no longer exists — erased from another session,
            // most likely. The session is over, and a body would have nothing true to say.
            return Unauthorized();
        }

        // Asked as sign-in asks it, so a wrong password here counts toward the lockout and a
        // locked-out account is refused alike: a stolen session must not be a way to guess the
        // password without limit (ADR 0156).
        var passwordResult = await signInManager.CheckPasswordSignInAsync(
            user, request.Password, lockoutOnFailure: true);

        if (!passwordResult.Succeeded)
        {
            return ValidationFailure(
                StatusCodes.Status400BadRequest,
                new Dictionary<string, string[]>
                {
                    [nameof(EraseAccountHttpRequest.Password)] = [words["IncorrectPassword"]]
                });
        }

        // Whether there is a trainer half is the store's to say, not the token's: a token issued
        // before its holder became a trainer would otherwise erase the account and leave the
        // trainer behind it. A token that disagrees with the store is answered as a session to
        // open again, and the erasure is asked once more with a token that knows (ADR 0156).
        var isTrainer = await trainerIdentities.GetByUserIdAsync(user.Id, cancellationToken) is not null;

        if (isTrainer != User.HasClaim(claim => claim.Type == TrainerClaims.TrainerId))
        {
            return Unauthorized();
        }

        using var transactionScope = new TransactionScope(TransactionScopeOption.Required,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted },
            TransactionScopeAsyncFlowOption.Enabled);

        // Read before the row is gone, and carried on the fact for the reason the address is:
        // this notice is the only one whose recipient stops existing before it is delivered
        // (ADR 0091).
        var language = await languages.ByUserIdAsync(user.Id, cancellationToken);

        // Staged, not sent: the row rides the save the trainer half is about to make, and
        // evaporates with the scope if anything below refuses (ADR 0002).
        await integrationEventPublisher.PublishAsync(
            new AccountErasedIntegrationEvent(
                user.Id, user.Email!, user.UserName!, language, isTrainer, timeProvider.GetUtcNow()),
            cancellationToken);

        // A member who is nobody's trainer has no trainer half to make the save, so the fact is
        // saved alone (ADR 0126).
        var erasureResult = isTrainer
            ? await EraseTrainerAsync(cancellationToken)
            : await SaveTheFactAloneAsync(cancellationToken);

        return await erasureResult.MatchAsync<IActionResult>(
            async () =>
            {
                var deletion = await userManager.DeleteAsync(user);

                if (!deletion.Succeeded)
                {
                    // Disposing without Complete() puts the trainer, the trainings and the fact
                    // back; the account that refused to go is exactly as it was.
                    return IdentityRejection(deletion.Errors);
                }

                transactionScope.Complete();

                return NoContent();
            },
            errors => ValueTask.FromResult<IActionResult>(this.Problem(StatusCodes.Status400BadRequest, errors)));
    }

    /// <summary>
    /// Reads the calling member's own account.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A 200 OK response carrying the account, or a 401 Unauthorized response when the token
    /// outlived its account.
    /// </returns>
    /// <remarks>
    /// The address a member's registration answers, and the one read a member who is nobody's
    /// trainer has about themselves (ADR 0126). Whether there is a trainer is read off the token,
    /// which is what every other trainer-guarded action trusts too.
    /// </remarks>
    [Authorize(Policy = MemberPolicy.Name)]
    [HttpGet("me")]
    [ProducesResponseType(typeof(AccountHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetCurrentAccount(CancellationToken cancellationToken = default)
    {
        var user = await userManager.GetUserAsync(User);

        if (user is null)
        {
            // A live token over an account that no longer exists, as the resend answers it.
            return Unauthorized();
        }

        var name = await accountNames.FindAsync(user.Id, cancellationToken);

        return Ok(new AccountHttpResponse
        {
            Id = user.Id,
            Username = user.UserName!,
            Email = user.Email!,
            EmailVerified = user.EmailConfirmed,
            Firstname = name?.Firstname,
            Lastname = name?.Lastname,
            IsTrainer = User.HasClaim(claim => claim.Type == TrainerClaims.TrainerId)
        });
    }

    // One answer for an account that already offers trainings, whether the check or the index said so.
    private ActionResult AlreadyATrainer() =>
        ValidationFailure(
            StatusCodes.Status409Conflict,
            new Dictionary<string, string[]> { [string.Empty] = [words["AlreadyATrainer"]] });

    // The save a trainer half would have made, for an erasure that has none: it flushes the
    // account fact staged before it, inside the same transaction.
    private async Task<Result> SaveTheFactAloneAsync(CancellationToken cancellationToken)
    {
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// The one answer a dead reset link gets, whatever killed it.
    /// </summary>
    /// <remarks>
    /// <see cref="InvalidCredentials"/>'s discipline, one flow over: a single method for every
    /// call site, so an expired link, a spent one and one for an address that never had an
    /// account cannot drift into distinguishable sentences.
    /// </remarks>
    private ActionResult RefusedLink() =>
        ValidationFailure(
            StatusCodes.Status400BadRequest,
            new Dictionary<string, string[]>
            {
                [nameof(ResetPasswordHttpRequest.Token)] =
                    [words["DeadResetLink"]]
            });

    /// <summary>
    /// The one answer a dead verification link gets, whatever killed it.
    /// </summary>
    /// <remarks>
    /// <see cref="RefusedLink"/>'s discipline for the sibling credential: one method, one fixed
    /// sentence, so a superseded link, a spent one and a fabricated one cannot drift into
    /// distinguishable answers (ADR 0090). No expiry in the sentence, because the credential has
    /// none — and the second half is there because "already spent" is the happy path's own echo:
    /// the visitor who double-clicked has nothing to fix but signing in.
    /// </remarks>
    private ActionResult RefusedVerificationLink() =>
        ValidationFailure(
            StatusCodes.Status400BadRequest,
            new Dictionary<string, string[]>
            {
                [nameof(VerifyEmailHttpRequest.Token)] =
                    [words["DeadVerificationLink"]]
            });

    /// <summary>
    /// The one answer sign-in gives to every way of failing.
    /// </summary>
    /// <remarks>
    /// One method for both call sites so they cannot drift apart: an unknown username and a wrong
    /// password must be indistinguishable, and a locked-out account must look like both, or the
    /// endpoint becomes an oracle for which accounts exist. No <c>domainErrors</c> either — a code
    /// naming which half failed would give away exactly what the shared sentence withholds.
    /// </remarks>
    private ActionResult InvalidCredentials()
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized,
            Title = "Unauthorized",
            Detail = words["InvalidCredentials"],
            Instance = Request.Path
        };

        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status401Unauthorized,
            ContentTypes = { "application/problem+json" }
        };
    }
}
