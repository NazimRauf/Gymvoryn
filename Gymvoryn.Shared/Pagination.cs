namespace Gymvoryn.Shared;

public sealed class PaginationRequest
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public int Page { get; }
    public int PageSize { get; }
    public int Offset => (Page - 1) * PageSize;

    public PaginationRequest(int page = 1, int pageSize = DefaultPageSize)
    {
        if (pageSize is < 1 or > MaxPageSize)
            throw new ArgumentOutOfRangeException(nameof(pageSize));
        if (page < 1 || (long)(page - 1) * pageSize > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(page));
        Page = page;
        PageSize = pageSize;
    }
}

public sealed class PaginatedResult<T>
{
    public IReadOnlyList<T> Items { get; }
    public PaginationRequest Request { get; }
    public int TotalCount { get; }
    public int TotalPages => TotalCount == 0 ? 0 : 1 + (TotalCount - 1) / Request.PageSize;

    public PaginatedResult(IEnumerable<T> items, PaginationRequest request, int totalCount)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegative(totalCount);
        var snapshot = items.Take(request.PageSize + 1).ToArray();
        if (snapshot.Length != Math.Clamp(totalCount - request.Offset, 0, request.PageSize))
            throw new ArgumentException("Page length does not match the total.", nameof(items));
        Items = Array.AsReadOnly(snapshot);
        Request = request;
        TotalCount = totalCount;
    }
}
