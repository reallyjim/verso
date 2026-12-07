namespace Verso.Application.Common;

/// <summary>The list response shape used by every paginated endpoint (docs/SPEC.md 11.1).</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

/// <summary>Page and page size from the query string, clamped to sensible values.</summary>
public readonly record struct Paging
{
    public const int DefaultPageSize = 24;
    public const int MaxPageSize = 100;

    public Paging(int? page, int? pageSize)
    {
        Page = Math.Max(page ?? 1, 1);
        PageSize = Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize);
    }

    public int Page { get; }

    public int PageSize { get; }

    public int Skip => (Page - 1) * PageSize;
}
