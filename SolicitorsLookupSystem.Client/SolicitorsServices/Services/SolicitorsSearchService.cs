using System.Runtime.CompilerServices;
using SolicitorsLookupSystem.Client.SolicitorsServices.Models;

namespace SolicitorsLookupSystem.Client.SolicitorsServices.Services;

/// <inheritdoc />
public sealed class SolicitorsSearchService : ISolicitorsSearchService
{
    private const int MaxConcurrentAreaRequests = 4;
    private static readonly TimeSpan LondonAreaTimeout = TimeSpan.FromSeconds(15);

    private readonly ISolicitorsComClient _client;
    private readonly ISolicitorsResultsParser _parser;
    private readonly LondonAreaResultsCache _londonAreaCache;
    private readonly ILogger<SolicitorsSearchService> _logger;

    /// <summary>
    /// Creates a service for conveyancing searches on Solicitors.com.
    /// </summary>
    /// <param name="client">The client used to retrieve pages from Solicitors.com.</param>
    /// <param name="parser">The parser used to extract firm listings from the fetched pages.</param>
    /// <param name="londonAreaCache">The cache for individual London areas.</param>
    /// <param name="logger">The logger for failed location and area searches.</param>
    public SolicitorsSearchService(
        ISolicitorsComClient client,
        ISolicitorsResultsParser parser,
        LondonAreaResultsCache londonAreaCache,
        ILogger<SolicitorsSearchService> logger)
    {
        _client = client;
        _parser = parser;
        _londonAreaCache = londonAreaCache;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SolicitorSearchResult>> SearchAsync(string location, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(location);

        var outcome = await SearchLocationAsync(location, cancellationToken);
        return outcome.Listings ?? throw new InvalidDataException($"No search outcome was available for {location}.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LocationSearchOutcome>> SearchAsync(IReadOnlyList<string> locations, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(locations);
        cancellationToken.ThrowIfCancellationRequested();

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var searchLocations = new List<string>();
        foreach (var location in locations)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(location, nameof(locations));
            var trimmedLocation = location.Trim();

            if (seen.Add(trimmedLocation))
                searchLocations.Add(trimmedLocation);
        }

        var outcomes = new List<LocationSearchOutcome>();

        // Search one location at a time so the London search retains its existing request limit.
        foreach (var location in searchLocations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                outcomes.Add(await SearchLocationAsync(location, cancellationToken));
            }
            catch (Exception error)
            {
                // Cancellation belongs to the whole batch. Other failures belong to this location.
                cancellationToken.ThrowIfCancellationRequested();
                _logger.LogError(error, "Couldn’t retrieve listings for {Location}.", location);
                outcomes.Add(new LocationSearchOutcome(location, null));
            }
        }

        return outcomes;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<LondonSearchProgress> SearchLondonAsync(bool forceRefresh, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var page = await GetSearchPageAsync("London", cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        if (!LondonDirectoryParser.IsDirectory(page))
        {
            yield return new LondonSearchProgress(_parser.Parse(page), [], 0, 0, 0);
            yield break;
        }

        await foreach (var progress in GetLondonResultsAsync(page, forceRefresh, cancellationToken))
            yield return progress;
    }

    private async Task<LocationSearchOutcome> SearchLocationAsync(string location, CancellationToken cancellationToken)
    {
        var page = await GetSearchPageAsync(location, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        if (LondonDirectoryParser.IsDirectory(page))
        {
            LondonSearchProgress? final = null;
            await foreach (var progress in GetLondonResultsAsync(page, false, cancellationToken))
                final = progress;

            if (final?.Listings is not { } listings)
                throw new InvalidDataException("None of the areas in the London directory could be read.");

            return new LocationSearchOutcome(location, listings) { LondonAreaNames = final.AreaNames };
        }

        return new LocationSearchOutcome(location, _parser.Parse(page));
    }

    private Task<SolicitorsComPage> GetSearchPageAsync(string location, CancellationToken cancellationToken)
    {
        // Solicitors.com uses hyphens between words in location paths, such as city-of-london.
        var locationWords = location.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var locationSlug = string.Join("-", locationWords).ToLowerInvariant();
        var searchPageUri = new Uri($"/conveyancing%2B{Uri.EscapeDataString(locationSlug)}.html", UriKind.Relative);

        return _client.GetPageAsync(searchPageUri, cancellationToken);
    }

    /// <summary>
    /// Searches the areas listed in the London directory and combines their firm listings.
    /// </summary>
    private async IAsyncEnumerable<LondonSearchProgress> GetLondonResultsAsync(SolicitorsComPage directory, bool forceRefresh, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Solicitors.com redirects a London search to an area directory. Follow its links to
        // reach the firm listings. The other locations from the project brief return listings directly.
        var areaLinks = LondonDirectoryParser.GetAreaLinks(directory);

        if (areaLinks.Count == 0)
            throw new InvalidDataException("The London directory did not contain any conveyancing area links.");

        var areaNames = Array.AsReadOnly(areaLinks.Select(area => area.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        var listingsByArea = new Dictionary<Uri, IReadOnlyList<SolicitorSearchResult>>();
        var pendingAreas = new List<(Uri Uri, string Name)>();
        var areasChecked = 0;
        var failedAreas = 0;

        foreach (var area in areaLinks)
        {
            var cached = _londonAreaCache.Get(area.Uri);

            if (cached is { } entry)
                listingsByArea[area.Uri] = entry.Listings;

            if (!forceRefresh && cached is { IsFresh: true })
                areasChecked++;
            else
                pendingAreas.Add(area);
        }

        yield return new LondonSearchProgress(CombineLondonListings(areaLinks, listingsByArea), areaNames, areasChecked,
            areaLinks.Count, failedAreas);

        // Keep stale listings visible, and replace each area only after a successful fetch.
        foreach (var batch in pendingAreas.Chunk(MaxConcurrentAreaRequests))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var areaResults = await Task.WhenAll(batch.Select(async area =>
                (area.Uri, Listings: await GetLondonAreaResultsAsync(area.Uri, cancellationToken))));
            cancellationToken.ThrowIfCancellationRequested();

            foreach (var area in areaResults)
            {
                areasChecked++;
                if (area.Listings is null)
                    failedAreas++;
                else
                    listingsByArea[area.Uri] = area.Listings;
            }

            yield return new LondonSearchProgress(CombineLondonListings(areaLinks, listingsByArea), areaNames, areasChecked,
                areaLinks.Count, failedAreas);
        }
    }

    private static IReadOnlyList<SolicitorSearchResult>? CombineLondonListings(IReadOnlyList<(Uri Uri, string Name)> areaLinks, Dictionary<Uri, IReadOnlyList<SolicitorSearchResult>> listingsByArea)
    {
        if (listingsByArea.Count == 0)
            return null;

        var results = new List<(SolicitorSearchResult Listing, HashSet<string> Areas)>();
        var areasByListing = new Dictionary<(string, string?, string?, string?, string?, Uri?), HashSet<string>>();
        foreach (var area in areaLinks)
        {
            if (!listingsByArea.TryGetValue(area.Uri, out var listings))
                continue;

            foreach (var listing in listings)
            {
                // A firm can appear on multiple area pages and must remain available in each area filter.
                var key = (listing.FirmName, listing.Location, listing.Address, listing.Postcode, listing.PhoneNumber, listing.ProfileUri);

                if (!areasByListing.TryGetValue(key, out var areas))
                {
                    areas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    areasByListing.Add(key, areas);
                    results.Add((listing, areas));
                }

                areas.Add(area.Name);
            }
        }

        return Array.AsReadOnly(results.Select(entry => WithLondonAreas(entry.Listing, entry.Areas)).ToArray());
    }

    private static SolicitorSearchResult WithLondonAreas(SolicitorSearchResult listing, HashSet<string> areas)
    {
        return new SolicitorSearchResult(
            listing.FirmName,
            listing.Location,
            listing.Address,
            listing.Postcode,
            listing.PhoneNumber,
            listing.ProfileUri)
        {
            LondonAreas = Array.AsReadOnly(areas.ToArray())
        };
    }

    private async Task<IReadOnlyList<SolicitorSearchResult>?> GetLondonAreaResultsAsync(Uri areaUri, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(LondonAreaTimeout);
            var page = await _client.GetPageAsync(areaUri, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            return _londonAreaCache.Store(areaUri, _parser.Parse(page));
        }
        catch (Exception error)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // A broken area link should not discard listings from the rest of London.
            _logger.LogWarning(error, "Skipping London area {AreaUri}.", areaUri);
            return null;
        }
    }
}
