using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Api.Controllers;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What every member does with their own account, whether or not they offer trainings.
/// </summary>
/// <remarks>
/// An account is a member first, and a trainer only by choice (ADR 0126). What would quietly undo
/// that is an account action put back behind the trainer policy, which a member who offers no
/// training fails — and a browser that asks another question than the API about who a member is.
/// </remarks>
public sealed class MemberRules
{
    private const string SessionPoliciesFile =
        "src/Web/TrainingHub.Blazor.Client/Authorization/SessionPolicies.cs";

    private const string AccountPages =
        "src/Web/TrainingHub.Blazor.Client/Pages/Account/";

    /// <summary>
    /// A member's own account, is guarded by the member policy, on the API and in the browser.
    /// </summary>
    /// <remarks>
    /// Four halves: every guarded action of the account controller asks for
    /// <see cref="MemberPolicy"/>, or for <see cref="AccountPolicy"/> where a rule of its own allows it, and never for <see cref="TrainerPolicy"/>; the browser declares the
    /// API's own policy name; every routed page of the account's folder carries it; and a trainer is
    /// created by becoming one and by nothing else — read off the compiled bodies
    /// (<see cref="CompiledCalls"/>), so a registration that made one again would fail here.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0126", "an account is a member: it follows trainings. Offering them is a choice a member makes once registered")]
    public void AMembersOwnAccount_IsGuardedByTheMemberPolicy_OnTheApiAndInTheBrowser()
    {
        var actions = typeof(AuthControllerBase)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(action => (action, policies: action.GetCustomAttributes<AuthorizeAttribute>()
                .Select(attribute => attribute.Policy)
                .OfType<string>()
                .ToArray()))
            .Where(entry => entry.policies.Length > 0)
            .Selected("guarded account action")
            .ToArray();

        // The account policy opens the doors an administrator shares with the members, held to the
        // two actions it opens by AnAdministrator_SharesTwoDoorsOfAnAccount_AndNoOther (ADR 0160, ADR 0206).
        var notTheMembers = actions
            .Where(entry => entry.policies.Any(policy => policy is not (MemberPolicy.Name or AccountPolicy.Name)))
            .Select(entry =>
                $"{nameof(AuthControllerBase)}.{entry.action.Name} asks for {string.Join(", ", entry.policies)}. " +
                $"What an account does with itself is every member's, and asks for {MemberPolicy.Name} (ADR 0126)");

        string[] browserDisagrees = SourceTree.ReadText(Absolute(SessionPoliciesFile))
            .Contains($"\"{MemberPolicy.Name}\"", StringComparison.Ordinal)
            ? []
            : [$"'{SessionPoliciesFile}' does not declare '{MemberPolicy.Name}', the policy the API guards a member's account with (ADR 0126)"];

        var unguardedPages = Directory.EnumerateFiles(Absolute(AccountPages), "*.razor", SearchOption.AllDirectories)
            .Where(page => SourceTree.ReadText(page).Contains("@page ", StringComparison.Ordinal))
            .Selected("routed account page")
            .Where(page => !SourceTree.ReadText(page)
                .Contains("[Authorize(Policy = SessionPolicies.Member)]", StringComparison.Ordinal))
            .Select(page =>
                $"'{SourceTree.Relative(page)}' is a member's own page and is not guarded by the member policy. " +
                "A bare [Authorize] would open it to an administrator, whose account has no member's doors (ADR 0126)");

        const string Creation = "CreateTrainerAsync";
        var expected = $"{typeof(AuthControllerBase).FullName}.{nameof(AuthControllerBase.BecomeTrainer)}";
        var creators = CompiledCalls.To(Solution.Backend, nameof(AuthControllerBase), Creation)
            .Select(caller => $"{caller.Owner}.{caller.Name}")
            .ToArray();

        var createdElsewhere = creators
            .Where(creator => creator != expected)
            .Select(creator =>
                $"{creator} creates a trainer. A trainer comes into being when a member asks to become one, " +
                $"through {nameof(AuthControllerBase.BecomeTrainer)} alone (ADR 0126)");

        string[] neverCreated = creators.Contains(expected)
            ? []
            : [$"{expected} no longer creates the trainer, so no member can become one (ADR 0126)"];

        notTheMembers.Concat(browserDisagrees).Concat(unguardedPages).Concat(createdElsewhere).Concat(neverCreated)
            .ShouldHold();
    }

    /// <summary>
    /// An administrator, shares two doors of an account with the members, and no other.
    /// </summary>
    /// <remarks>
    /// <see cref="AccountPolicy"/> asks only whether somebody is signed in, which is what ADR 0078
    /// warned a bare <c>[Authorize]</c> does. It is fine for a password and for the language an
    /// account is written to in, and wrong for anything else a member does, so the rule holds it to
    /// exactly those two actions of the API, and to one page of the browser, the password's, which
    /// declares the policy under the API's own name. The language has no page: its selector is
    /// offered to visitors too.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0160",
        "every signed-in account changes its own password, an administrator's included")]
    [ArchitectureRule("0206",
        "every signed-in account chooses the language it is written to in, an administrator's included: " +
        "the language and the password are the two doors of an account an administrator shares with the members")]
    public void AnAdministrator_SharesTwoDoorsOfAnAccount_AndNoOther()
    {
        string[] expectedActions =
        [
            $"{nameof(AuthControllerBase)}.{nameof(AuthControllerBase.ChangePassword)}",
            $"{nameof(AuthControllerBase)}.{nameof(AuthControllerBase.SetLanguage)}"
        ];
        var actions = Solution.Hosts
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => typeof(Microsoft.AspNetCore.Mvc.ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .SelectMany(controller => controller.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Where(action => action.GetCustomAttributes<AuthorizeAttribute>(inherit: true)
                .Any(attribute => attribute.Policy == AccountPolicy.Name))
            .Select(action => $"{action.DeclaringType!.Name}.{action.Name}")
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var expectedPage = "src/Web/TrainingHub.Blazor.Client/Pages/Password/ChangePassword.razor";
        var pages = Directory.EnumerateFiles(Absolute("src/Web/TrainingHub.Blazor.Client"), "*.razor", SearchOption.AllDirectories)
            .Where(file => SourceTree.ReadText(file)
                .Contains("[Authorize(Policy = SessionPolicies.Account)]", StringComparison.Ordinal))
            .Select(SourceTree.Relative)
            .ToArray();

        string[] browserDisagrees = SourceTree.ReadText(Absolute(SessionPoliciesFile))
            .Contains($"\"{AccountPolicy.Name}\"", StringComparison.Ordinal)
            ? []
            : [$"'{SessionPoliciesFile}' does not declare '{AccountPolicy.Name}', the policy the API guards one's own password with (ADR 0160)"];

        actions.Except(expectedActions)
            .Select(action =>
                $"{action} asks only for a signed-in caller. That door opens a member's action to an administrator, " +
                $"and is held to {string.Join(" and ", expectedActions)} (ADR 0160, ADR 0206)")
            .Concat(expectedActions.Except(actions).Select(action =>
                $"{action} no longer asks for {AccountPolicy.Name}, so an administrator is refused a choice " +
                "every account makes about itself (ADR 0160, ADR 0206)"))
            .Concat(pages.Where(page => page != expectedPage).Select(page =>
                $"'{page}' asks only for a signed-in caller; in the browser, that door is the password page's alone (ADR 0160)"))
            .Concat(pages.Contains(expectedPage)
                ? []
                : [$"'{expectedPage}' is not guarded by the account policy, so the administrator's menu leads to a refusal (ADR 0160)"])
            .Concat(browserDisagrees)
            .ShouldHold();
    }

    private static string Absolute(string relative) =>
        Path.Combine(SourceTree.RepositoryRoot, relative.Replace('/', Path.DirectorySeparatorChar));
}
