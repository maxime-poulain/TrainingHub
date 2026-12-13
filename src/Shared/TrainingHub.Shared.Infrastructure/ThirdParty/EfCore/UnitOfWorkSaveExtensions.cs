using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Infrastructure.ThirdParty.EfCore;

/// <summary>
/// The save every unit of work makes, whichever context it commits.
/// </summary>
/// <remarks>
/// Each bounded context has a unit of work of its own, over a session of its own (ADR 0114), and
/// all of them owe their callers the same two answers: a lost race and a duplicate key leave as
/// the kernel's exceptions, never as the provider's. Written once here so a second context cannot
/// translate one of them differently, or forget to.
/// </remarks>
public static class UnitOfWorkSaveExtensions
{
    // SQL Server error numbers for a duplicate key: 2601 is a unique index
    // violation, 2627 a unique constraint (primary key included) violation.
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    /// <summary>
    /// Saves the context's pending changes, and answers a conflict in the kernel's words.
    /// </summary>
    /// <param name="context">The session a unit of work commits.</param>
    /// <param name="cancellationToken">A token to cancel the save.</param>
    /// <returns>The number of state entries written.</returns>
    /// <exception cref="ConcurrencyConflictException">
    /// An aggregate was changed by someone else since it was read.
    /// </exception>
    /// <exception cref="UniqueConstraintViolationException">
    /// The database refused a duplicate key.
    /// </exception>
    public static async Task<int> SaveChangesAsUnitOfWorkAsync(
        this DbContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        try
        {
            return await context.SaveChangesAsync(cancellationToken);
        }
        // Checked before the DbUpdateException branch below: a concurrency failure
        // is a DbUpdateException too, and this is the more specific case.
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(
                "The aggregate was modified by someone else since it was read.",
                ex);
        }
        catch (DbUpdateException ex) when (ex.GetBaseException()
            is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            throw new UniqueConstraintViolationException(
                "The database rejected the changes because a unique constraint was violated.",
                ex);
        }
    }
}
