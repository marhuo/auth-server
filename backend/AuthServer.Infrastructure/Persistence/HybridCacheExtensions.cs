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

    // Items by id or name: cached ones from the cache, the rest with one load call, which are then
    // cached. Values that are not found are not cached. The result is unordered.
    public static async Task<List<T>> GetOrLoadAsync<TKey, T>(
        this HybridCache cache,
        IReadOnlyCollection<TKey> values,
        Func<TKey, string> key,
        Func<T, TKey> valueOf,
        Func<List<TKey>, Task<List<T>>> load,
        HybridCacheEntryOptions options)
        where T : class
    {
        var found = new List<T>();
        var missing = new List<TKey>();

        foreach (var value in values.Distinct())
        {
            var cached = await cache.GetOrCreateAsync(key(value), _ => ValueTask.FromResult<T?>(null), ReadOnly);
            if (cached is null)
                missing.Add(value);
            else
                found.Add(cached);
        }

        if (missing.Count == 0)
            return found;

        var loaded = await load(missing);
        foreach (var item in loaded)
            await cache.SetAsync(key(valueOf(item)), item, options);

        found.AddRange(loaded);
        return found;
    }
}
