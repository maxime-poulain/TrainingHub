using System.Net;
using System.Net.Http.Headers;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Api.Contracts.Auth;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Catalog.Api.Contracts.Trainers;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// A member who is nobody's trainer, over HTTP (ADR 0126).
/// </summary>
/// <remarks>
/// An account is a member first and a trainer by choice. These facts hold both halves on both
/// hosts: a registration that opens an account alone, the account's own read, the doors every
/// member keeps — language, verification, leaving — the trainer surface that stays shut, and the
/// one door through which a member becomes a trainer.
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class MemberTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource, IServiceScopeSource
{
    /// <summary>
    /// A registration opens a member's account, answers its address, and the account reads back its
    /// name and that it is nobody's trainer.
    /// </summary>
    [Fact]
    public async Task Register_AsAMember_AnswersTheAccount_AndReadsItBack()
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest(firstname: "Grace");

        var registered = await AuthHelper.RegisterAsync(client, request);

        registered.StatusCode.Should().Be(HttpStatusCode.Created);
        registered.Headers.Location!.AbsolutePath.Should().Be("/Auth/me");
        var accountId = await registered.Content.ReadFromJsonAsync<Guid>();

        var token = await AuthHelper.LoginAsync(client, request.Username, request.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var account = await client.GetFromJsonAsync<AccountHttpResponse>("/Auth/me");

        account!.Id.Should().Be(accountId);
        account.Username.Should().Be(request.Username);
        account.Firstname.Should().Be("Grace");
        account.Lastname.Should().Be(request.Lastname);
        account.IsTrainer.Should().BeFalse();
        account.EmailVerified.Should().BeFalse("nobody clicked the link yet");
    }

    /// <summary>
    /// A member is refused the trainer surface, and keeps every door of their own account.
    /// </summary>
    [Fact]
    public async Task AMember_IsRefusedTheTrainerSurface_AndKeepsTheirAccountsDoors()
    {
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);

        (await member.GetAsync("/Trainer/me")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await member.GetAsync("/Training/my-trainings")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await member.GetAsync("/Auth/me")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await member.PutAsJsonAsync("/Auth/language", new SetAccountLanguageHttpRequest { Language = "fr" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await member.PostAsync("/Auth/resend-verification", null))
            .StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    /// <summary>
    /// A trainer's account reads back as a trainer's.
    /// </summary>
    [Fact]
    public async Task ATrainersAccount_SaysItIsATrainers()
    {
        var trainer = await AuthHelper.RegisterAndGetAuthenticatedClientAsync(Factory);

        var account = await trainer.GetFromJsonAsync<AccountHttpResponse>("/Auth/me");

        account!.IsTrainer.Should().BeTrue();
        account.EmailVerified.Should().BeTrue();
        account.Firstname.Should().Be("Test");
    }

    /// <summary>
    /// A member leaves: the account is gone, and signing in with it is answered as an unknown one.
    /// </summary>
    [Fact]
    public async Task AMember_ErasesTheirAccount()
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();
        (await AuthHelper.RegisterAsync(client, request)).StatusCode.Should().Be(HttpStatusCode.Created);
        var token = await AuthHelper.LoginAsync(client, request.Username, request.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var erased = await client.PostAsJsonAsync("/Auth/erase-account", new EraseAccountHttpRequest { Password = request.Password });

        erased.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var again = await Factory.CreateClient().PostAsJsonAsync(
            "/Auth/login", new LoginHttpRequest { Username = request.Username, Password = request.Password });
        again.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// A member becomes a trainer: the answer is the trainer's address and a token that names it,
    /// the trainer surface opens with that token, and asking twice is a conflict.
    /// </summary>
    [Fact]
    public async Task AMember_BecomesATrainer_AndIsHandedATokenThatSaysSo()
    {
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);
        var account = await member.GetFromJsonAsync<AccountHttpResponse>("/Auth/me");

        var becoming = await AuthHelper.BecomeTrainerAsync(member, "Ada", "Lovelace", "ada.lovelace@example.com");

        becoming.StatusCode.Should().Be(HttpStatusCode.Created);
        becoming.Headers.Location!.AbsolutePath.Should().Be("/Trainer/me");
        var answer = await becoming.Content.ReadFromJsonAsync<BecomeTrainerHttpResponse>();
        answer!.TrainerId.Should().NotBeEmpty();

        (await member.GetAsync("/Trainer/me")).StatusCode.Should().Be(
            HttpStatusCode.Forbidden, "the token held before names no trainer");

        member.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", answer.Token);
        var trainer = await member.GetFromJsonAsync<TrainerHttpResponse>("/Trainer/me");
        trainer!.Id.Should().Be(answer.TrainerId);
        trainer.Firstname.Should().Be("Ada");
        trainer.ContactEmail.Should().Be("ada.lovelace@example.com");
        (await member.GetFromJsonAsync<AccountHttpResponse>("/Auth/me"))!.IsTrainer.Should().BeTrue();
        (await member.GetFromJsonAsync<AccountHttpResponse>("/Auth/me"))!.Firstname.Should().Be(
            account!.Firstname, "the account keeps the name it registered with; the trainer's is public and its own");

        (await AuthHelper.BecomeTrainerAsync(member, "Ada", "Lovelace", "ada.lovelace@example.com"))
            .StatusCode.Should().Be(HttpStatusCode.Conflict, "an account offers trainings once");
    }

    /// <summary>
    /// A contact address the trainer's own rules refuse leaves the member a member.
    /// </summary>
    /// <remarks>
    /// <c>a@b</c> is on the side of ADR 0043's disagreement that matters: the contract only asks for
    /// presence, and the trainer's <c>Email</c> refuses it.
    /// </remarks>
    [Fact]
    public async Task ARefusedContactAddress_LeavesTheMemberAMember()
    {
        var member = await AuthHelper.RegisterAndGetAuthenticatedMemberAsync(Factory);

        var becoming = await AuthHelper.BecomeTrainerAsync(member, "Ada", "Lovelace", "a@b");

        becoming.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await member.GetFromJsonAsync<AccountHttpResponse>("/Auth/me"))!.IsTrainer.Should().BeFalse();
    }

    /// <summary>
    /// A caller with no session cannot become a trainer.
    /// </summary>
    [Fact]
    public async Task AnAnonymousCaller_CannotBecomeATrainer()
        => (await AuthHelper.BecomeTrainerAsync(Factory.CreateClient(), "Ada", "Lovelace", "ada@example.com"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

    /// <summary>
    /// An administrator does not become a trainer: their account has no member's doors (ADR 0051).
    /// </summary>
    [Fact]
    public async Task AnAdministrator_CannotBecomeATrainer()
    {
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        (await AuthHelper.BecomeTrainerAsync(administrator, "Ada", "Lovelace", "ada@example.com"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await administrator.GetAsync("/Auth/me")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>
    /// An administrator chooses the language their account is written to in, and choosing again
    /// replaces the choice (ADR 0206).
    /// </summary>
    /// <remarks>
    /// Read back through the query the administration's alert reads its recipients from
    /// (ADR 0197), so the choice is proven where it matters rather than in a table.
    /// </remarks>
    [Fact]
    public async Task AnAdministrator_ChoosesTheLanguageTheyAreWrittenToIn()
    {
        var account = await AuthHelper.CreateAdministratorAsync(Factory);
        var administrator = Factory.CreateClient();
        var token = await AuthHelper.LoginAsync(administrator, account.Username, account.Password);
        administrator.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        (await LanguageOnFileAsync(account)).Should().BeNull("an account provisioned by hand states no language");

        (await ChooseLanguageAsync(administrator, "fr")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await LanguageOnFileAsync(account)).Should().Be("fr");

        (await ChooseLanguageAsync(administrator, "ru")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await LanguageOnFileAsync(account)).Should().Be("ru");

        (await ChooseLanguageAsync(administrator, "de")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await LanguageOnFileAsync(account)).Should().Be("ru", "a refused choice changes nothing");
    }

    /// <summary>
    /// The language and the password open nothing else: every other door of a member stays shut to
    /// an administrator (ADR 0126, ADR 0206).
    /// </summary>
    [Fact]
    public async Task AnAdministrator_IsRefusedTheOtherDoorsOfAMember()
    {
        var administrator = await AuthHelper.SignInAsAdministratorAsync(Factory);

        (await administrator.GetAsync("/Auth/me")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await administrator.PostAsync("/Auth/resend-verification", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await administrator.PostAsJsonAsync("/Auth/erase-account", new EraseAccountHttpRequest { Password = "a-long-test-password" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await administrator.GetAsync("/Enrollment/mine")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>
    /// A caller with no session has no account to record a language on.
    /// </summary>
    [Fact]
    public async Task AnAnonymousCaller_CannotChooseAnAccountsLanguage()
        => (await ChooseLanguageAsync(Factory.CreateClient(), "fr"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

    private static Task<HttpResponseMessage> ChooseLanguageAsync(HttpClient client, string language) =>
        client.PutAsJsonAsync("/Auth/language", new SetAccountLanguageHttpRequest { Language = language });

    private async Task<string?> LanguageOnFileAsync(AuthHelper.AdministratorAccount account)
    {
        using var scope = Factory.CreateScope();
        var administrators = await scope.ServiceProvider
            .GetRequiredService<IAdministrationAccountQuery>()
            .GetAllAsync();

        return administrators.Single(on => on.EmailAddress == $"{account.Username}@example.com").Language;
    }
}
