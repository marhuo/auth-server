using System.Linq.Expressions;
using AuthServer.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AuthServer.Infrastructure.Persistence.Ef;

public static class QueryableExtensions
{
    // WHERE key > After ORDER BY key LIMIT pageSize + 1. The extra row tells whether there is a next page.
    // The key must be unique.
    public static async Task<KeysetPagedList<TDomain>> ToKeysetPagedListAsync<TEntity, TDomain>(
        this IQueryable<TEntity> source,
        KeysetPagedListQuery query,
        Expression<Func<TEntity, string>> key,
        Func<TEntity, TDomain> toDomain)
    {
        var pageSize = Math.Clamp(query.PageSize, 1, KeysetPagedListQuery.MaxPageSize);

        if (query.After is { } after)
            source = source.Where(KeyAfter(key, after));

        var rows = await source.OrderBy(key).Take(pageSize + 1).ToListAsync();
        var page = rows.Take(pageSize).ToList();
        var nextCursor = rows.Count > pageSize ? key.Compile()(page[^1]) : null;

        return new KeysetPagedList<TDomain>(page.Select(toDomain).ToList(), nextCursor, query.After is not null);
    }

    // Builds row => key(row) > after. C# has no ">" for strings, so string.Compare.
    private static Expression<Func<TEntity, bool>> KeyAfter<TEntity>(Expression<Func<TEntity, string>> key, string after)
    {
        Expression<Func<string>> afterValue = () => after;
        var compare = Expression.Call(
            typeof(string).GetMethod(nameof(string.Compare), [typeof(string), typeof(string)])!,
            key.Body,
            afterValue.Body);

        return Expression.Lambda<Func<TEntity, bool>>(
            Expression.GreaterThan(compare, Expression.Constant(0)), key.Parameters);
    }

    public static string ToContainsPattern(this string searchTerm) =>
        $"%{searchTerm.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
}
