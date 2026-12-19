using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AwesomeAssertions;
using TrainingHub.Shared.Api.Contracts.Auth;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// Changing a password while signed in (ADR 0159), proven against the real store and the real
/// mailbox: the current password is the proof, the new one is Identity's to judge, and the owner
/// hears of the change at their own address.
/// </summary>
public abstract class PasswordChangeTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource, IMailboxSource, IServiceScopeSource
{
    private const string NewPassword = "a-brand-new-password";

    private const string ChangedSubject = "Your TrainingHub password was changed";

    /// <summary>
    /// A member who changes their password, signs in with the new one only, and is told at their
    /// own address.
    /// </summary>
    [Fact]
    public async Task AChangedPassword_SignsInAlone_AndRingsTheAlarm()
    {
        // Arrange
        var account = await RegisterSignedInAsync();

        // Act
        var response = await ChangeAsync(account.Client, account.Password, NewPassword, NewPassword);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await SignInAsync(account.Username, account.Password)).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized, "the old password died with the change");
        (await SignInAsync(account.Username, NewPassword)).StatusCode
            .Should().Be(HttpStatusCode.OK);

        var notice = await Mailbox.WaitForEmailAsync(Factory, account.Email, ChangedSubject);

        notice.Should().Contain(account.Username, "the alarm greets the account it rings for");
    }

    /// <summary>
    /// An administrator changes their own password as a member does, signs in with the new one
    /// only, and is told at their own address (ADR 0160).
    /// </summary>
    [Fact]
    public async Task AnAdministrator_ChangesTheirOwnPassword()
    {
        // Arrange
        var administrator = await AuthHelper.CreateAdministratorAsync(Factory);
        var client = Factory.CreateClient();
        var token = await AuthHelper.LoginAsync(client, administrator.Username, administrator.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await ChangeAsync(client, administrator.Password, NewPassword, NewPassword);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SignInAsync(administrator.Username, administrator.Password)).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized, "the old password died with the change");
        (await SignInAsync(administrator.Username, NewPassword)).StatusCode.Should().Be(HttpStatusCode.OK);

        var notice = await Mailbox.WaitForEmailAsync(Factory, $"{administrator.Username}@example.com", ChangedSubject);
        notice.Should().Contain(administrator.Username, "the alarm rings for an administrator's account too");
    }

    /// <summary>
    /// A wrong current password, changes nothing and is answered on its own field.
    /// </summary>
    [Fact]
    public async Task AWrongCurrentPassword_ChangesNothing()
    {
        var account = await RegisterSignedInAsync();

        var response = await ChangeAsync(account.Client, "not-the-password-at-all", NewPassword, NewPassword);

        (await FieldsAsync(response)).Should().ContainKey(nameof(ChangePasswordHttpRequest.CurrentPassword));
        (await SignInAsync(account.Username, account.Password)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Wrong current passwords count toward the lockout, as at sign-in: five of them lock the
    /// account (ADR 0156).
    /// </summary>
    [Fact]
    public async Task WrongCurrentPasswords_LockTheAccountAsSignInDoes()
    {
        var account = await RegisterSignedInAsync();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await ChangeAsync(account.Client, "not-the-password-at-all", NewPassword, NewPassword);
        }

        (await SignInAsync(account.Username, account.Password)).IsSuccessStatusCode
            .Should().BeFalse("five wrong passwords locked the account, wherever they were typed");
    }

    /// <summary>
    /// A new password the policy refuses, or one typed differently twice, changes nothing and is
    /// answered on the field at fault.
    /// </summary>
    [Fact]
    public async Task ANewPasswordThePolicyRefuses_OrMistyped_ChangesNothing()
    {
        var account = await RegisterSignedInAsync();

        var tooShort = await ChangeAsync(account.Client, account.Password, "short", "short");
        var mistyped = await ChangeAsync(account.Client, account.Password, NewPassword, NewPassword + "!");

        (await FieldsAsync(tooShort)).Should().ContainKey(nameof(ChangePasswordHttpRequest.NewPassword));
        (await FieldsAsync(mistyped)).Should().ContainKey(nameof(ChangePasswordHttpRequest.ConfirmNewPassword));
        (await SignInAsync(account.Username, account.Password)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Nobody signed in, changes no password.
    /// </summary>
    [Fact]
    public async Task AnAnonymousCaller_IsRefused()
    {
        var response = await ChangeAsync(Factory.CreateClient(), "whatever-it-was", NewPassword, NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// A token that outlived its account, changes nothing: the session is over.
    /// </summary>
    [Fact]
    public async Task ATokenThatOutlivedItsAccount_IsRefused()
    {
        var account = await RegisterSignedInAsync();
        (await account.Client.PostAsJsonAsync("/Auth/erase-account", new EraseAccountHttpRequest
        {
            Password = account.Password
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var response = await ChangeAsync(account.Client, account.Password, NewPassword, NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>What the change needs to know about the account a fact just registered.</summary>
    private sealed record Account(HttpClient Client, string Username, string Email, string Password);

    /// <summary>Registers a fresh member and signs it in, because the change is its owner's act.</summary>
    private async Task<Account> RegisterSignedInAsync()
    {
        var client = Factory.CreateClient();
        var request = AuthHelper.CreateUniqueRegisterRequest();
        (await AuthHelper.RegisterAsync(client, request)).EnsureSuccessStatusCode();

        var token = await AuthHelper.LoginAsync(client, request.Username, request.Password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return new Account(client, request.Username, request.Email, request.Password);
    }

    private static Task<HttpResponseMessage> ChangeAsync(
        HttpClient client, string current, string replacement, string confirmation) =>
        client.PostAsJsonAsync("/Auth/change-password", new ChangePasswordHttpRequest
        {
            CurrentPassword = current,
            NewPassword = replacement,
            ConfirmNewPassword = confirmation
        });

    private Task<HttpResponseMessage> SignInAsync(string username, string password) =>
        Factory.CreateClient().PostAsJsonAsync("/Auth/login", new LoginHttpRequest
        {
            Username = username,
            Password = password
        });

    /// <summary>The fields a 400 problem document names.</summary>
    private static async Task<IReadOnlyDictionary<string, JsonElement>> FieldsAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return problem.RootElement.GetProperty("errors").EnumerateObject()
            .ToDictionary(field => field.Name, field => field.Value.Clone());
    }
}
