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
    /// <see cref="MemberPolicy"/> and never for <see cref="TrainerPolicy"/>; the browser declares the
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

        var notTheMembers = actions
            .Where(entry => entry.policies.Any(policy => policy != MemberPolicy.Name))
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

    private static string Absolute(string relative) =>
        Path.Combine(SourceTree.RepositoryRoot, relative.Replace('/', Path.DirectorySeparatorChar));
}
