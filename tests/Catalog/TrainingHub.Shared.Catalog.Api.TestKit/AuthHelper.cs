using System.Net.Http.Headers;
using AwesomeAssertions;
using TrainingHub.Shared.Api.Contracts.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Api.Authorization;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// Registration and sign-in over HTTP. Both stacks derive their auth controllers from the
/// same <c>AuthControllerBase</c>, so the routes and payloads are identical and this helper
/// serves either one.
/// </summary>
public static class AuthHelper
{
    internal const string MemberPassword = "a-long-test-password";
    private static int _counter;

    /// <summary>
    /// Create unique register request.
    /// </summary>
    /// <param name="firstname">The first name — a marker some test-only consumers key on, such as
    /// <see cref="FailOnceWhenTrainerCreatedIntegrationEventHandler.Marker"/>.</param>
    public static RegisterHttpRequest CreateUniqueRegisterRequest(string firstname = "Test")
    {
        var id = Interlocked.Increment(ref _counter);
        return new RegisterHttpRequest
        {
            Username = $"testuser{id}",
            Email = $"testuser{id}@example.com",
            Password = MemberPassword,
            ConfirmPassword = MemberPassword,
            Firstname = firstname,
            Lastname = $"User{id}"
        };
    }

    /// <summary>
    /// Register async.
    /// </summary>
    public static async Task<HttpResponseMessage> RegisterAsync(HttpClient client, RegisterHttpRequest request)
    {
        return await client.PostAsJsonAsync("/Auth/register", request);
    }

    /// <summary>
    /// Registers a member, signs them in and makes them a trainer under the name and address they
    /// registered with, the way the "become a trainer" page would (ADR 0126).
    /// </summary>
    /// <param name="client">A client with no session; it is left signed in as the new trainer.</param>
    /// <param name="request">The registration.</param>
    /// <returns>The answer to becoming a trainer: <c>201</c> at <c>/Trainer/me</c> when it worked.</returns>
    public static async Task<HttpResponseMessage> RegisterTrainerAsync(HttpClient client, RegisterHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);

        (await RegisterAsync(client, request)).EnsureSuccessStatusCode();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await LoginAsync(client, request.Username, request.Password));

        var becoming = await BecomeTrainerAsync(client, request.Firstname, request.Lastname, request.Email);

        if (becoming.IsSuccessStatusCode)
        {
            // The token that names the trainer replaces the member's, as the BFF's session does.
            var answer = await becoming.Content.ReadFromJsonAsync<BecomeTrainerHttpResponse>();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", answer!.Token);
        }

        return becoming;
    }

    /// <summary>
    /// Makes the signed-in member a trainer under the name and address they registered with, and
    /// leaves the client holding the token that says so.
    /// </summary>
    /// <param name="client">A client signed in as the member.</param>
    /// <param name="request">The registration the member was opened with.</param>
    public static async Task BecomeTrainerAsync(HttpClient client, RegisterHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);

        var becoming = await BecomeTrainerAsync(client, request.Firstname, request.Lastname, request.Email);
        becoming.EnsureSuccessStatusCode();

        var answer = await becoming.Content.ReadFromJsonAsync<BecomeTrainerHttpResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", answer!.Token);
    }

    /// <summary>
    /// Asks for the signed-in member to become a trainer.
    /// </summary>
    public static async Task<HttpResponseMessage> BecomeTrainerAsync(
        HttpClient client, string firstname, string lastname, string contactEmail)
    {
        ArgumentNullException.ThrowIfNull(client);

        return await client.PostAsJsonAsync("/Auth/become-trainer", new BecomeTrainerHttpRequest
        {
            Firstname = firstname,
            Lastname = lastname,
            ContactEmail = contactEmail
        });
    }

    /// <summary>
    /// Login async.
    /// </summary>
    public static async Task<string> LoginAsync(HttpClient client, string username, string password)
    {
        var response = await client.PostAsJsonAsync("/Auth/login", new LoginHttpRequest
        {
            Username = username,
            Password = password
        });

        response.EnsureSuccessStatusCode();
        var loginResponse = await response.Content.ReadFromJsonAsync<LoginHttpResponse>();
        return loginResponse!.Token;
    }

    /// <remarks>
    /// Takes the capabilities rather than the fixture. <c>WebApplicationFactory&lt;TEntryPoint&gt;</c>
    /// would drag its entry-point type parameter into every shared test that signs a caller in,
    /// and the shared tests are generic over the fixture precisely so they do not have to name a
    /// host. Both concrete fixtures satisfy both capabilities, so no call site changed.
    /// <para>
    /// The account comes back <em>verified</em>, flipped through a service scope rather than by
    /// clicking an emailed link: every flow that is not about the verification needs a caller
    /// the create door admits, and a hundred tests each fishing a token out of the mailbox would
    /// prove the round-trip a hundred redundant times. The honest click lives in exactly one
    /// place, <c>EmailVerificationTest</c> (ADR 0090) — the aging precedent
    /// <c>PasswordRecoveryTest</c> set, promoted to a helper because everybody needs this one.
    /// </para>
    /// </remarks>
    public static Task<HttpClient> RegisterAndGetAuthenticatedClientAsync<TFactory>(TFactory factory)
        where TFactory : IHttpClientSource, IServiceScopeSource
        => RegisterAndSignInAsync(factory, asTrainer: true);

    /// <summary>
    /// Registers a member who is nobody's trainer, verified, and answers a client signed in as them
    /// (ADR 0126).
    /// </summary>
    public static Task<HttpClient> RegisterAndGetAuthenticatedMemberAsync<TFactory>(TFactory factory)
        where TFactory : IHttpClientSource, IServiceScopeSource
        => RegisterAndSignInAsync(factory, asTrainer: false);

    private static async Task<HttpClient> RegisterAndSignInAsync<TFactory>(TFactory factory, bool asTrainer)
        where TFactory : IHttpClientSource, IServiceScopeSource
    {
        ArgumentNullException.ThrowIfNull(factory);

        var client = factory.CreateClient();
        var request = CreateUniqueRegisterRequest();

        // Verified before the trainer exists, so the token becoming one answers is already the
        // token of a verified account — though verification is read from the store, never the token.
        (await RegisterAsync(client, request)).EnsureSuccessStatusCode();
        await MarkEmailVerifiedAsync(factory, request.Username);

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await LoginAsync(client, request.Username, request.Password));

        if (asTrainer)
        {
            await BecomeTrainerAsync(client, request);
        }

        return client;
    }

    /// <summary>
    /// Marks an account's address as proven, the way the emailed click would have.
    /// </summary>
    /// <remarks>
    /// Through the host's own <see cref="UserManager{TUser}"/>, because no route through the API
    /// sets the flag without the emailed token — which is the property under test elsewhere and
    /// scaffolding here (ADR 0090).
    /// </remarks>
    /// <param name="factory">The suite's fixture.</param>
    /// <param name="username">The account whose address is declared proven.</param>
    public static async Task MarkEmailVerifiedAsync(IServiceScopeSource factory, string username)
    {
        ArgumentNullException.ThrowIfNull(factory);

        using var scope = factory.CreateScope();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();

        var user = await userManager.FindByNameAsync(username);
        user!.EmailConfirmed = true;

        (await userManager.UpdateAsync(user)).Succeeded.Should().BeTrue();
    }

    /// <summary>
    /// An account that holds the administrator role and is nobody's trainer.
    /// </summary>
    /// <param name="Username">The account's username, for signing in.</param>
    /// <param name="Password">The password it was created with.</param>
    public sealed record AdministratorAccount(string Username, string Password);

    /// <summary>
    /// Creates an account with no trainer attached and grants it the administrator role.
    /// </summary>
    /// <remarks>
    /// Through the host's own <see cref="UserManager{TUser}"/> rather than over HTTP, and that is
    /// the point rather than a shortcut: <c>POST /Auth/register</c> creates a trainer along with
    /// the account, so no route through the API produces the caller this exercises. There is
    /// deliberately no endpoint that grants a role either (ADR 0051) — in Development a start-up
    /// seeder does it, and everywhere else a database operation does.
    /// </remarks>
    /// <param name="factory">The suite's fixture.</param>
    public static async Task<AdministratorAccount> CreateAdministratorAsync(IServiceScopeSource factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        var id = Interlocked.Increment(ref _counter);
        var account = new AdministratorAccount($"admin{id}", "a-long-test-password");

        using var scope = factory.CreateScope();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roleManager.RoleExistsAsync(IdentityRoles.Administrator))
        {
            await roleManager.CreateAsync(new IdentityRole<Guid>(IdentityRoles.Administrator));
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();

        var user = new IdentityUser<Guid>
        {
            UserName = account.Username,
            Email = $"{account.Username}@example.com"
        };

        // Thrown rather than asserted: this is arrangement, and a failure here is a broken fixture
        // rather than a failing claim — the same reason RegisterAsync's callers reach for
        // EnsureSuccessStatusCode.
        Succeeded(await userManager.CreateAsync(user, account.Password), "create the account");
        Succeeded(await userManager.AddToRoleAsync(user, IdentityRoles.Administrator), "grant the role");

        return account;
    }

    /// <summary>
    /// Creates an administrator and hands back a client carrying their token.
    /// </summary>
    /// <typeparam name="TFactory">The suite's fixture, which must both lend a scope and hand out
    /// clients — the account is made through the container and used over the wire.</typeparam>
    /// <param name="factory">The suite's fixture.</param>
    public static async Task<HttpClient> SignInAsAdministratorAsync<TFactory>(TFactory factory)
        where TFactory : IServiceScopeSource, IHttpClientSource
    {
        ArgumentNullException.ThrowIfNull(factory);

        var account = await CreateAdministratorAsync(factory);

        var client = factory.CreateClient();
        var token = await LoginAsync(client, account.Username, account.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private static void Succeeded(IdentityResult result, string what)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"The fixture could not {what}: " +
                string.Join(", ", result.Errors.Select(error => error.Description)));
        }
    }

    /// <summary>
    /// Registers an account, then signs in with the wrong password, and answers what came back.
    /// </summary>
    /// <remarks>
    /// The arrangement rather than the assertion, because two tests need it and neither is about
    /// it: one holds the status to 401, the other holds the body to the problem shape ADR 0004
    /// requires. Registering first is what makes the refusal about the password — an unknown
    /// username is refused too, identically and on purpose, so a test that skipped the registration
    /// would pass without proving anything about credentials.
    /// </remarks>
    /// <param name="factory">The suite's fixture.</param>
    /// <returns>The response to the refused sign-in.</returns>
    public static async Task<HttpResponseMessage> SignInWithTheWrongPasswordAsync(IHttpClientSource factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        var client = factory.CreateClient();
        var request = CreateUniqueRegisterRequest();
        (await RegisterAsync(client, request)).EnsureSuccessStatusCode();

        return await client.PostAsJsonAsync("/Auth/login", new LoginHttpRequest
        {
            Username = request.Username,
            Password = "wrong_password"
        });
    }
}
