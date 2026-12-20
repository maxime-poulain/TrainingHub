using TrainingHub.Shared.Common.Pagination;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>Count every eligible item while retaining only the requested page in memory.</summary>
internal sealed class StreamingPage<T>(PageRequest paging)
{
    private readonly List<T> _items = [];
    private readonly long _skip = (paging.Page - 1L) * paging.PageSize;
    private int _total;

    public void Include(T item)
    {
        if (_total >= _skip && _items.Count < paging.PageSize)
        {
            _items.Add(item);
        }

        _total++;
    }

    public PagedResult<T> ToPagedResult() => new(_items, paging.Page, paging.PageSize, _total);
}
