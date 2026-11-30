namespace AuthServer.Domain.Common;

public class KeysetPagedListQuery
{
    public const int MaxPageSize = 100;

    // The previous page's NextCursor. Null for the first page.
    public string? After { get; init; }
    public int PageSize { get; init; } = 20;
    public string? SearchTerm { get; init; }
}
