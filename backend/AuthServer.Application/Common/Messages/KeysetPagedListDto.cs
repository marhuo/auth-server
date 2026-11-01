using AuthServer.Domain.Common;

namespace AuthServer.Application.Common.Messages;

public class KeysetPagedListDto<T>
{
    public required IReadOnlyList<T> Items { get; init; }

    // The last item's sort value. Null on the last page.
    public required string? NextCursor { get; init; }
    public required bool HasNext { get; init; }
    public required bool HasPrevious { get; init; }
}

public static class KeysetPagedListDtoExtensions
{
    extension<T>(KeysetPagedList<T> source)
    {
        public KeysetPagedListDto<TDto> ToDto<TDto>(Func<T, TDto> map) => new()
        {
            Items = source.Items.Select(map).ToList(),
            NextCursor = source.NextCursor,
            HasNext = source.HasNext,
            HasPrevious = source.HasPrevious
        };
    }
}
