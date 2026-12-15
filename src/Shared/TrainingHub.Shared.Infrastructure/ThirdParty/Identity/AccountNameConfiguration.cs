using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TrainingHub.Shared.Infrastructure.ThirdParty.Identity;

/// <summary>
/// Maps the account holder's name to its table in the Identity store.
/// </summary>
/// <remarks>
/// Keyed by the account and cascading with it, like the language preference; applied by name by
/// the Identity context for the reason that configuration records (ADR 0091, ADR 0126). Fifty
/// characters a part, the bound the registration contract and the trainer's own name share.
/// </remarks>
public static class AccountNameConfiguration
{
    /// <summary>
    /// The longest a first or a last name may be.
    /// </summary>
    public const int MaximumLength = 50;

    /// <summary>
    /// Configures the table, the account-keyed identity and the two name columns.
    /// </summary>
    /// <param name="builder">The builder for the entity.</param>
    public static void Configure(EntityTypeBuilder<AccountName> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AccountName");

        builder.HasKey(name => name.UserId);

        builder.Property(name => name.UserId)
            .ValueGeneratedNever();

        builder.Property(name => name.Firstname)
            .IsRequired()
            .HasMaxLength(MaximumLength);

        builder.Property(name => name.Lastname)
            .IsRequired()
            .HasMaxLength(MaximumLength);

        builder.HasOne<IdentityUser<Guid>>()
            .WithOne()
            .HasForeignKey<AccountName>(name => name.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
