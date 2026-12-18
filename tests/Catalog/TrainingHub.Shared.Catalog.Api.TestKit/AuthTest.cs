using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainers;
using TrainingHub.Shared.Api.Contracts.Auth;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// Registration and sign-in over HTTP.
/// </summary>
/// <remarks>
/// Both hosts derive their auth controllers from the same <c>AuthControllerBase</c> and supply only
/// how the trainer is created — through an application service on one, a dispatched command on the
/// other. These assertions belong to both, and used to be two files that agreed on everything
/// except which two cases each had forgotten: duplicate-username was tested on one host and
/// duplicate-email on the other, for one method that checks both codes.
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class AuthTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource
{
    // -- Register --

    /// <summary>
    /// Register, valid data, returns 201 with the address of the account.
    /// </summary>
    /// <remarks>
    /// A registration opens a member's account, whose one address is <c>/Auth/me</c>; a trainer
    /// comes later, through <c>POST /Auth/become-trainer</c> (ADR 0126).
    /// </remarks>
    [Fact]
    public async Task Register_ValidData_Returns201WithTheAddressOfTheAccount()
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();

        var response = await AuthHelper.RegisterAsync(client, request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await response.Content.ReadFromJsonAsync<Guid>()).Should().NotBeEmpty();
        response.Headers.Location!.AbsolutePath.Should().Be("/Auth/me");
    }

    /// <summary>
    /// Register, creates no trainer.
    /// </summary>
    [Fact]
    public async Task Register_CreatesNoTrainer()
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();
        (await AuthHelper.RegisterAsync(client, request)).EnsureSuccessStatusCode();

        var token = await AuthHelper.LoginAsync(client, request.Username, request.Password);
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);

        (await client.GetAsync("/Trainer/me")).StatusCode.Should().Be(
            HttpStatusCode.Forbidden, "offering trainings is a choice made after registering (ADR 0126)");
    }

    /// <summary>
    /// Becoming a trainer, publishes a location that serves the trainer.
    /// </summary>
    [Fact]
    public async Task BecomingATrainer_PublishesALocationThatServesTheTrainer()
    {
        var client = Factory.CreateClient();

        var response = await AuthHelper.RegisterTrainerAsync(client, AuthHelper.CreateUniqueRegisterRequest());

        // The base controller names that action by string, across assemblies, and a rename would
        // otherwise leave Location pointing nowhere with nothing to say so. The helper left the
        // client holding the token that names the trainer.
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await client.GetAsync(response.Headers.Location)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Becoming a trainer, without a bio, answers a null bio.
    /// </summary>
    [Fact]
    public async Task BecomingATrainer_WithoutABio_AnswersANullBio()
    {
        var client = Factory.CreateClient();
        (await AuthHelper.RegisterTrainerAsync(client, AuthHelper.CreateUniqueRegisterRequest())).EnsureSuccessStatusCode();

        // Becoming a trainer carries no bio, so the Bio column is null. This pins the round trip
        // through the database: an absent bio must come back as null, never as an empty value
        // object the mapping conjured out of a null column. See ADR 0032.
        var trainer = await client.GetFromJsonAsync<TrainerHttpResponse>("/Trainer/me");

        trainer!.Bio.Should().BeNull();
    }

    /// <summary>
    /// Register, duplicate email, returns 409.
    /// </summary>
    [Fact]
    public async Task Register_DuplicateEmail_Returns409()
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();
        (await AuthHelper.RegisterAsync(client, request)).EnsureSuccessStatusCode();

        var duplicate = AuthHelper.CreateUniqueRegisterRequest();
        var response = await AuthHelper.RegisterAsync(client, new RegisterHttpRequest
        {
            Username = duplicate.Username,
            Email = request.Email,
            Password = duplicate.Password,
            ConfirmPassword = duplicate.ConfirmPassword,
            Firstname = "Dup",
            Lastname = "User"
        });

        // The request is well-formed; what it asks for is taken. Nothing the caller can fix by
        // re-reading it, which is the line between 400 and 409.
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>
    /// Register, duplicate username, returns 409.
    /// </summary>
    [Fact]
    public async Task Register_DuplicateUsername_Returns409()
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();
        (await AuthHelper.RegisterAsync(client, request)).EnsureSuccessStatusCode();

        var duplicate = AuthHelper.CreateUniqueRegisterRequest();
        var response = await AuthHelper.RegisterAsync(client, new RegisterHttpRequest
        {
            Username = request.Username,
            Email = duplicate.Email,
            Password = duplicate.Password,
            ConfirmPassword = duplicate.ConfirmPassword,
            Firstname = "Dup",
            Lastname = "User"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>
    /// A registration in French, is refused in French: Identity's refusal and the API's own
    /// sentence alike (ADR 0158).
    /// </summary>
    [Fact]
    public async Task ARegistrationInFrench_IsRefusedInFrench()
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr");
        var request = AuthHelper.CreateUniqueRegisterRequest();

        var tooShort = await AuthHelper.RegisterAsync(client, new RegisterHttpRequest
        {
            Username = request.Username,
            Email = request.Email,
            Password = "court",
            ConfirmPassword = "court",
            Firstname = "Test",
            Lastname = "User"
        });
        var mismatched = await AuthHelper.RegisterAsync(client, new RegisterHttpRequest
        {
            Username = request.Username,
            Email = request.Email,
            Password = request.Password,
            ConfirmPassword = "something_else",
            Firstname = "Test",
            Lastname = "User"
        });

        (await FirstMessageAsync(tooShort, "Password"))
            .Should().Be("Un mot de passe doit compter au moins 12 caractères.");
        (await FirstMessageAsync(mismatched, "ConfirmPassword"))
            .Should().Be("Le mot de passe et sa confirmation ne correspondent pas.");
    }

    /// <summary>The first message a problem document holds for a field.</summary>
    private static async Task<string?> FirstMessageAsync(HttpResponseMessage response, string field)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return problem.RootElement.GetProperty("errors").GetProperty(field)[0].GetString();
    }

    /// <summary>
    /// Register, password mismatch, returns 400.
    /// </summary>
    [Fact]
    public async Task Register_PasswordMismatch_Returns400()
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();

        var response = await AuthHelper.RegisterAsync(client, new RegisterHttpRequest
        {
            Username = request.Username,
            Email = request.Email,
            Password = request.Password,
            ConfirmPassword = "something_else",
            Firstname = "Test",
            Lastname = "User"
        });

        // Malformed rather than taken: the caller can fix this by re-reading their own request,
        // which is exactly what separates it from the two above.
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Register, too short a firstname, returns 400 before anything is created.
    /// </summary>
    /// <remarks>
    /// The gate that used to be a <c>NotEmpty()</c> in one host's command validator, and is now the
    /// contract's own <c>[StringLength(50, MinimumLength = 2)]</c> — the same bound
    /// <c>EditTrainerHttpRequest</c> has always carried, so the two ways into a <c>Trainer</c>
    /// refuse the same names (ADR 0043). Asserted here rather than on a validator because here is
    /// where it now happens: at model binding, on both hosts, before any handler runs.
    /// <para>
    /// The unit tests this replaces asserted a rule that had been dead on the edit path — the
    /// annotation already rejected the request — and live on the registration path only because
    /// nothing bounded the body. Both are one rule now, in one place.
    /// </para>
    /// </remarks>
    [Fact]
    public async Task Register_TooShortAFirstname_Returns400()
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();

        var response = await AuthHelper.RegisterAsync(client, new RegisterHttpRequest
        {
            Username = request.Username,
            Email = request.Email,
            Password = request.Password,
            ConfirmPassword = request.Password,
            Firstname = "A",
            Lastname = "User"
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Answered as a field map by [ApiController], which is what a form on the other side needs:
        // the name of the field that was refused, not a domain code about a value object that was
        // never built.
        (await response.Content.ReadAsStringAsync()).Should().Contain("Firstname");
    }

    // -- Login --

    /// <summary>
    /// Login, valid credentials, returns token.
    /// </summary>
    [Fact]
    public async Task Login_ValidCredentials_ReturnsToken()
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();
        (await AuthHelper.RegisterAsync(client, request)).EnsureSuccessStatusCode();

        var response = await client.PostAsJsonAsync("/Auth/login", new LoginHttpRequest
        {
            Username = request.Username,
            Password = request.Password
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var loginResponse = await response.Content.ReadFromJsonAsync<LoginHttpResponse>();
        loginResponse!.Token.Should().NotBeNullOrEmpty();
    }

    /// <summary>
    /// Login, invalid password, returns 401.
    /// </summary>
    [Fact]
    public async Task Login_InvalidPassword_Returns401()
    {
        var response = await AuthHelper.SignInWithTheWrongPasswordAsync(Factory);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Login, unknown username, answers exactly like a wrong password.
    /// </summary>
    [Fact]
    public async Task Login_UnknownUsername_AnswersExactlyLikeAWrongPassword()
    {
        var client = Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/Auth/login", new LoginHttpRequest
        {
            Username = "nobody_by_that_name",
            Password = "whatever"
        });

        // Same status and same sentence as a wrong password, deliberately: telling the two apart
        // would make this endpoint an oracle for which accounts exist. The two call sites go
        // through one method so they cannot drift.
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Invalid username or password.");
    }
}
