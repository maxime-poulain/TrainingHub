using System.Runtime.CompilerServices;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>Read namesakes in stable batches before applying the caller's eligibility criteria.</summary>
internal static class Namesakes
{
    internal static async IAsyncEnumerable<IReadOnlyList<AccountMatchDto>> FindAsync(
        string firstname, string lastname, IAccountSearch accounts,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var offset = 0; ; offset += PageRequest.MaxPageSize)
        {
            var batch = await accounts.FindByNameAsync(
                firstname, lastname, offset, PageRequest.MaxPageSize, cancellationToken);
            if (batch.Count == 0)
            {
                yield break;
            }

            yield return batch;
            if (batch.Count < PageRequest.MaxPageSize)
            {
                yield break;
            }
        }
    }
}
