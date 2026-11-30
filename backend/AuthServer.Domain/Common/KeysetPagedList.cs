namespace AuthServer.Domain.Common;

public class KeysetPagedList<T>(IReadOnlyList<T> items, string? nextCursor, bool hasPrevious)
{
    public IReadOnlyList<T> Items { get; } = items;

    // The last item's sort value. Null on the last page.
    public string? NextCursor { get; } = nextCursor;

    public bool HasNext => NextCursor is not null;

    public bool HasPrevious { get; } = hasPrevious;
}
