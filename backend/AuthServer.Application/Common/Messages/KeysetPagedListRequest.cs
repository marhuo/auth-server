namespace AuthServer.Application.Common.Messages;

public class KeysetPagedListRequest
{
    // The previous page's NextCursor. Null for the first page.
    public string? After { get; set; }
    public int PageSize { get; set; } = 20;
    public string? SearchTerm { get; set; }
}
