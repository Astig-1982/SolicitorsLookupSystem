using Microsoft.Extensions.Caching.Memory;
using SolicitorsLookupSystem.Client.SolicitorsServices.Models;

namespace SolicitorsLookupSystem.Client.SolicitorsServices.Services;

/// <summary>
/// Retains successful London area listings independently of the combined London results.
/// </summary>
public sealed class LondonAreaResultsCache(TimeProvider clock) : IDisposable
{
    private static readonly TimeSpan FreshnessWindow = TimeSpan.FromHours(24);
    private static readonly TimeSpan RetentionWindow = TimeSpan.FromDays(7);
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 512 });

    public (IReadOnlyList<SolicitorSearchResult> Listings, bool IsFresh)? Get(Uri uri)
    {
        if (!_cache.TryGetValue<CacheEntry>(uri, out var entry) || entry is null)
            return null;

        return (entry.Listings, clock.GetUtcNow() - entry.FetchedAt < FreshnessWindow);
    }

    public IReadOnlyList<SolicitorSearchResult> Store(Uri uri, IReadOnlyList<SolicitorSearchResult> listings)
    {
        var snapshot = Array.AsReadOnly(listings.ToArray());
        _cache.Set(uri, new CacheEntry(snapshot, clock.GetUtcNow()), new MemoryCacheEntryOptions
        {
            Size = 1,
            AbsoluteExpirationRelativeToNow = RetentionWindow
        });
        return snapshot;
    }

    public void Dispose()
    {
        _cache.Dispose();
    }

    private sealed record CacheEntry(IReadOnlyList<SolicitorSearchResult> Listings, DateTimeOffset FetchedAt);
}
