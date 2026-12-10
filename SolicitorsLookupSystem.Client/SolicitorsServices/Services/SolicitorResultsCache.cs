using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.Extensions.Caching.Memory;
using SolicitorsLookupSystem.Client.SolicitorsServices.Models;

namespace SolicitorsLookupSystem.Client.SolicitorsServices.Services;

/// <summary>
/// Stores successful location searches and shares refresh requests for the same location.
/// </summary>
public sealed class SolicitorResultsCache : IDisposable
{
    private static readonly TimeSpan FreshnessWindow = TimeSpan.FromHours(24);
    private static readonly TimeSpan RetentionWindow = TimeSpan.FromDays(7);

    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 64 });
    private readonly ConcurrentDictionary<string, Lazy<Task<LocationSearchOutcome>>> _refreshes = new();
    private readonly object _londonLock = new();
    private readonly List<ChannelWriter<LondonSearchProgress>> _londonListeners = [];
    private LondonSearchProgress? _latestLondonProgress;
    private bool _londonRefreshInProgress;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHostApplicationLifetime _hostLifetime;
    private readonly TimeProvider _clock;

    public SolicitorResultsCache(
        IServiceScopeFactory scopeFactory,
        IHostApplicationLifetime hostLifetime,
        TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _hostLifetime = hostLifetime;
        _clock = clock;
    }

    /// <summary>
    /// Gets retained results and indicates whether they need refreshing.
    /// </summary>
    public (IReadOnlyList<SolicitorSearchResult> Listings, IReadOnlyList<string> LondonAreaNames, bool IsFresh, int FailedLondonAreas)? Get(string location)
    {
        var key = GetKey(location);

        if (!_cache.TryGetValue<CacheEntry>(key, out var entry) || entry is null)
            return null;

        var isFresh = entry.FailedLondonAreas == 0 && _clock.GetUtcNow() - entry.FetchedAt < FreshnessWindow;
        return (entry.Listings, entry.LondonAreaNames, isFresh, entry.FailedLondonAreas);
    }

    /// <summary>
    /// Fetches fresh listings and caches successful results, including confirmed empty listings.
    /// </summary>
    public Task<LocationSearchOutcome> RefreshAsync(string location, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var key = GetKey(location);
        var refresh = _refreshes.GetOrAdd(key, _ => new Lazy<Task<LocationSearchOutcome>>(
            () => FetchAsync(key, location)));

        // A page can stop waiting without cancelling a shared fetch needed by another page.
        return refresh.Value.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Joins the shared London refresh and streams its latest progress to this page.
    /// </summary>
    public async IAsyncEnumerable<LondonSearchProgress> RefreshLondonAsync(bool forceRefresh, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var updates = Channel.CreateBounded<LondonSearchProgress>(new BoundedChannelOptions(1)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropOldest
        });
        bool shouldStart;
        lock (_londonLock)
        {
            shouldStart = !_londonRefreshInProgress;
            _londonRefreshInProgress = true;
            _londonListeners.Add(updates.Writer);

            if (_latestLondonProgress is { } progress)
                updates.Writer.TryWrite(progress);
        }

        if (shouldStart)
            _ = FetchLondonAsync(forceRefresh);

        try
        {
            await foreach (var progress in updates.Reader.ReadAllAsync(cancellationToken))
                yield return progress;
        }
        finally
        {
            // Selecting a different location detaches the page while retaining the shared crawl.
            lock (_londonLock)
            {
                _londonListeners.Remove(updates.Writer);
            }
        }
    }

    public void Dispose()
    {
        _cache.Dispose();
    }

    private async Task<LocationSearchOutcome> FetchAsync(string key, string location)
    {
        try
        {
            // Resolve a fresh typed HTTP client for each refresh from this singleton cache.
            using var scope = _scopeFactory.CreateScope();
            var search = scope.ServiceProvider.GetRequiredService<ISolicitorsSearchService>();
            var outcomes = await search.SearchAsync([location], _hostLifetime.ApplicationStopping);
            var outcome = outcomes[0];

            if (outcome.Listings is { } listings)
            {
                var snapshot = Array.AsReadOnly(listings.ToArray());
                var areaNames = Array.AsReadOnly(outcome.LondonAreaNames.ToArray());
                Store(key, new CacheEntry(snapshot, areaNames, _clock.GetUtcNow()));
                return new LocationSearchOutcome(location, snapshot) { LondonAreaNames = areaNames };
            }

            return outcome;
        }
        finally
        {
            _refreshes.TryRemove(key, out _);
        }
    }

    private async Task FetchLondonAsync(bool forceRefresh)
    {
        Exception? failure = null;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var search = scope.ServiceProvider.GetRequiredService<ISolicitorsSearchService>();
            await foreach (var progress in search.SearchLondonAsync(forceRefresh, _hostLifetime.ApplicationStopping))
            {
                if (progress.AreasChecked == progress.TotalAreas && progress.Listings is { } listings)
                    Store("london", new CacheEntry(listings, progress.AreaNames, _clock.GetUtcNow(), progress.FailedAreas));

                lock (_londonLock)
                {
                    _latestLondonProgress = progress;
                    foreach (var listener in _londonListeners)
                        listener.TryWrite(progress);
                }
            }
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            lock (_londonLock)
            {
                foreach (var listener in _londonListeners)
                    listener.TryComplete(failure);

                _londonListeners.Clear();
                _latestLondonProgress = null;
                _londonRefreshInProgress = false;
            }
        }
    }

    private void Store(string key, CacheEntry entry)
    {
        _cache.Set(key, entry, new MemoryCacheEntryOptions
        {
            Size = 1,
            AbsoluteExpirationRelativeToNow = RetentionWindow
        });
    }

    private static string GetKey(string location)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(location);
        var words = location.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join("-", words).ToLowerInvariant();
    }

    private sealed record CacheEntry(
        IReadOnlyList<SolicitorSearchResult> Listings,
        IReadOnlyList<string> LondonAreaNames,
        DateTimeOffset FetchedAt,
        int FailedLondonAreas = 0);
}
