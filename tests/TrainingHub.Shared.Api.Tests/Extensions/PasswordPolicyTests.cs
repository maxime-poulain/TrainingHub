using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Api.Extensions;
using Xunit;

namespace TrainingHub.Shared.Api.Tests.Extensions;

/// <summary>
/// The password an account is held to: twelve characters of anything, and no rule about which kinds
/// of character they must mix (ADR 0156).
/// </summary>
public sealed class PasswordPolicyTests
{
    /// <summary>
    /// The policy, asks for length alone.
    /// </summary>
    [Fact]
    public void ThePolicy_AsksForTwelveCharacters_AndNoComposition()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:TrainingContext"] = "Server=unused;Database=unused"
            })
            .Build();
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddApiIdentity(configuration)
            .BuildServiceProvider();

        var password = provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Password;

        password.RequiredLength.Should().Be(12);
        password.RequireLowercase.Should().BeFalse();
        password.RequireUppercase.Should().BeFalse();
        password.RequireDigit.Should().BeFalse();
        password.RequireNonAlphanumeric.Should().BeFalse();
    }
}
