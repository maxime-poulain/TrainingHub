using System.Runtime.CompilerServices;
using TrainingHub.Shared.Common.Pagination;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>Read namesakes in stable batches before applying the caller's eligibility criteria.</summary>
internal static class Namesakes
{
    internal static async IAsyncEnumerable<IReadOnlyList<T>> FindAsync<T>(
        string firstname, string lastname,
        Func<string, string, int, int, CancellationToken, Task<IReadOnlyList<T>>> find,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var offset = 0; ; offset += PageRequest.MaxPageSize)
        {
            var batch = await find(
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
