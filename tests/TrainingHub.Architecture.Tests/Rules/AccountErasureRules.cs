using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Architecture.Tests.Framework;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// The erasure's farewell (ADR 0085), held to the property the whole notice depends on: the fact
/// carries its own destination.
/// </summary>
/// <remarks>
/// The transaction and the password gate are held next door, in <see cref="TransactionRules"/>,
/// beside the registration they mirror. What this file holds is the fact's shape — because the
/// sanction notices resolve their address at delivery and a refactoring toward that familiar
/// pattern would compile, pass every unit test that mocks the sender, and mail nobody: the row
/// the address would be resolved from is the row this fact announces the death of.
/// </remarks>
public sealed class AccountErasureRules
{
    /// <summary>
    /// The farewell, carries its address.
    /// </summary>
    [Fact]
    [ArchitectureRule("0085",
        "the erasure's fact carries the address it will be delivered to, because gone is the " +
        "only state the fact is ever true in and nothing can be asked at delivery")]
    public void TheFarewell_CarriesItsAddress()
    {
        var expected = new[]
        {
            nameof(AccountErasedIntegrationEvent.UserId),
            nameof(AccountErasedIntegrationEvent.Email),
            nameof(AccountErasedIntegrationEvent.Username),

            // The fourth member since ADR 0091, admitted here for exactly this rule's own reason:
            // the language the farewell is written in is read from the same place its address is,
            // and for this one notice that place is the fact — because the account it would
            // otherwise be read from is the one being erased.
            nameof(AccountErasedIntegrationEvent.Language),

            // The fifth since ADR 0158, for the same reason again: whether the account was a
            // trainer decides the farewell's words, and the store that knew is gone at delivery.
            nameof(AccountErasedIntegrationEvent.WasTrainer),

            // The sixth since ADR 0227, about a refund and not the farewell: the instant of the
            // erasure decides what a seat given back is owed, and a delivery only knows its own.
            nameof(AccountErasedIntegrationEvent.ErasedAt),
        };

        var properties = typeof(AccountErasedIntegrationEvent).GetProperties();

        properties
            .Selected("property the erasure's fact declares")
            .Where(property => !expected.Contains(property.Name, StringComparer.Ordinal))
            .Select(property =>
                $"AccountErasedIntegrationEvent.{property.Name} is not one of the six members " +
                "this fact carries — the account, the address the farewell goes to, the name it " +
                "greets (ADR 0085), the language it is written in (ADR 0091), whether it was a " +
                "trainer's (ADR 0158), and when it was erased (ADR 0227)")
            .Concat(properties.Any(property => property.Name == nameof(AccountErasedIntegrationEvent.Email))
                ? []
                : new[]
                {
                    "AccountErasedIntegrationEvent no longer declares Email. A farewell that " +
                    "resolves its address at delivery resolves it from a row this fact announces " +
                    "the death of, and mails nobody",
                })
            .ShouldHold();
    }
}
