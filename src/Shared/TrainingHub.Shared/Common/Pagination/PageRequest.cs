namespace TrainingHub.Shared.Common.Pagination;

/// <summary>
/// The page a caller asks for.
/// </summary>
/// <remarks>
/// One value for every consumer of a page — the CQRS query that carries it, the layered
/// application service that receives it, the repository question that takes it — so the bounds
/// exist once instead of once per stack. It used to be the query side's <c>PagedQuery</c> base
/// class; harmonizing the two stacks turned it into shared vocabulary, beside <c>Result</c>,
/// because a page request is no more a query-side concept than a failure is.
/// <para>
/// The bounds are enforced at the HTTP boundary, where a caller can be told which field is wrong;
/// they are restated here as construction defaults so that a request built in code — a test, a
/// future caller that is not a controller — is paged rather than unbounded by omission.
/// </para>
/// </remarks>
public sealed class PageRequest
{
    /// <summary>
    /// The largest page the API will serve.
    /// </summary>
    /// <remarks>
    /// The cap is the whole point of the exercise. Without it, <c>?pageSize=1000000</c> restores
    /// precisely the unbounded read this work set out to remove.
    /// </remarks>
    public const int MaxPageSize = 100;

    /// <summary>
    /// The page size used when a caller does not ask for one.
    /// </summary>
    public const int DefaultPageSize = 20;

    /// <summary>
    /// The page to return, counted from 1.
    /// </summary>
    /// <remarks>
    /// Its storage is the compiler's (<c>field</c>): the initializer writes it directly, and every
    /// other write goes through the clamp in <c>init</c>, so no member of this type can reach the
    /// value around it.
    /// </remarks>
    public int Page
    {
        get;
        init => field = value < 1 ? 1 : value;
    } = 1;

    /// <summary>
    /// How many items to return, never more than <see cref="MaxPageSize"/>.
    /// </summary>
    /// <remarks>
    /// Clamped rather than rejected. A caller reaching this type has already passed the boundary,
    /// where an out-of-range value is answered with a message naming the field; what is left here
    /// is a request built in code, and for that one the cap is a server policy to apply, not an
    /// error to raise.
    /// <para>
    /// Too large is capped, but a size of zero or less falls back to <see cref="DefaultPageSize"/>
    /// rather than to one. In code that value is what an unset field looks like —
    /// <c>default(int)</c> — and answering it with a single item would be a page nobody asked for,
    /// silently, which is exactly the omission these defaults exist to cover.
    /// </para>
    /// </remarks>
    public int PageSize
    {
        get;
        init => field = value switch
        {
            <= 0 => DefaultPageSize,
            > MaxPageSize => MaxPageSize,
            _ => value
        };
    } = DefaultPageSize;

    /// <summary>
    /// How many items come before the page, never more than <see cref="int.MaxValue"/>.
    /// </summary>
    /// <remarks>
    /// Multiplied as <see cref="long"/>, so a large page number stays past the end of the list
    /// instead of wrapping to a negative number or to the rows of another page. The cap costs
    /// nothing, because a list counts its rows in an <see cref="int"/> too.
    /// </remarks>
    public int Offset => (int)Math.Min((Page - 1L) * PageSize, int.MaxValue);
}
