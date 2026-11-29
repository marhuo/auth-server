using Microsoft.Extensions.Caching.Hybrid;

namespace AuthServer.Infrastructure.Persistence;

public static class HybridCacheExtensions
{
    // Reads the cache only: never calls the factory and never writes.
    private static readonly HybridCacheEntryOptions ReadOnly = new()
    {
        Flags = HybridCacheEntryFlags.DisableUnderlyingData
            | HybridCacheEntryFlags.DisableLocalCacheWrite
            | HybridCacheEntryFlags.DisableDistributedCacheWrite
    };

    // Items by id: cached ones from the cache, the rest with one load call, which are then cached.
    // Ids that are not found are not cached. The result is unordered.
    public static async Task<List<T>> GetOrLoadByIdsAsync<T>(
        this HybridCache cache,
        IReadOnlyCollection<Guid> ids,
        Func<Guid, string> key,
        Func<T, Guid> idOf,
        Func<List<Guid>, Task<List<T>>> load,
        HybridCacheEntryOptions options)
        where T : class
    {
        var found = new List<T>();
        var missing = new List<Guid>();

        foreach (var id in ids.Distinct())
        {
            var cached = await cache.GetOrCreateAsync(key(id), _ => ValueTask.FromResult<T?>(null), ReadOnly);
            if (cached is null)
                missing.Add(id);
            else
                found.Add(cached);
        }

        if (missing.Count == 0)
            return found;

        var loaded = await load(missing);
        foreach (var item in loaded)
            await cache.SetAsync(key(idOf(item)), item, options);

        found.AddRange(loaded);
        return found;
    }
}
