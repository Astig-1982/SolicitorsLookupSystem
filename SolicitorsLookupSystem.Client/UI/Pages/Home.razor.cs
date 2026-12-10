using Microsoft.AspNetCore.Components;
using SolicitorsLookupSystem.Client.SolicitorsServices.Models;
using SolicitorsLookupSystem.Client.SolicitorsServices.Services;

namespace SolicitorsLookupSystem.Client.UI.Pages;

public partial class Home : IDisposable
{
    private const string InitialLocation = "Bradford";
    private const string LondonLocation = "London";

    private static readonly string[] DefaultLocations =
        [LondonLocation, "Birmingham", "Leeds", "Manchester", "Sheffield", InitialLocation, "Liverpool", "Bristol"];

    private readonly CancellationTokenSource _pageLifetime = new();
    private readonly List<string> _locations = [.. DefaultLocations];
    private readonly HashSet<string> _selectedLocations = new(StringComparer.OrdinalIgnoreCase) { InitialLocation };
    private readonly Dictionary<string, IReadOnlyList<SolicitorSearchResult>> _resultsByLocation = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _failedLocations = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedSet<string> _londonAreaNames = new(LondonAreas.DefaultNames, StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<SolicitorSearchResult> _results = [];
    private IReadOnlyList<SolicitorSearchResult> _visibleResults = [];
    private string _firmName = string.Empty;
    private string _appliedFirmName = string.Empty;
    private string _londonArea = string.Empty;
    private string? _searchError;
    private bool _isLoading;
    private CancellationTokenSource? _londonLoad;
    private LondonSearchProgress? _londonProgress;
    private int _failedLondonAreas;
    private bool _showLondonCompletion;

    [Inject]
    private SolicitorResultsCache ResultsCache { get; set; } = default!;

    [Inject]
    private ILogger<Home> Logger { get; set; } = default!;

    private string? EmptyResultsMessage
    {
        get
        {
            if (_selectedLocations.Count == 0)
                return "Select a location to search.";

            if (_results.Count > 0)
                return "No firms match that name in the current results.";

            return _resultsByLocation.Count > 0 ? "No listings found." : null;
        }
    }

    public void Dispose()
    {
        _pageLifetime.Cancel();
        _pageLifetime.Dispose();
    }

    protected override Task OnInitializedAsync()
    {
        return GetDataAsync([InitialLocation]);
    }

    private Task ToggleLocationAsync(string location)
    {
        if (_isLoading)
            return Task.CompletedTask;

        if (_selectedLocations.Contains(location))
        {
            DeselectLocation(location);
            return Task.CompletedTask;
        }

        _selectedLocations.Add(location);
        return GetDataAsync([location]);
    }

    private void RemoveLocation(string location)
    {
        if (_isLoading || !_locations.Remove(location))
            return;

        DeselectLocation(location);
    }

    private void DeselectLocation(string location)
    {
        _selectedLocations.Remove(location);
        _resultsByLocation.Remove(location);
        _failedLocations.Remove(location);
        _searchError = null;

        if (IsLondon(location))
        {
            _londonArea = string.Empty;
            _londonLoad?.Cancel();
            _londonLoad = null;
            _londonProgress = null;
            _failedLondonAreas = 0;
            _showLondonCompletion = false;
        }

        UpdateResults();
    }

    private Task AddLocationAsync(string location)
    {
        if (_isLoading || !_selectedLocations.Add(location))
            return Task.CompletedTask;

        if (!_locations.Contains(location, StringComparer.OrdinalIgnoreCase))
            _locations.Add(location);

        return GetDataAsync([location]);
    }

    private Task RefreshResultsAsync()
    {
        return GetDataAsync(_locations.Where(_selectedLocations.Contains).ToArray(), forceRefresh: true);
    }

    private async Task GetDataAsync(IReadOnlyList<string> locations, bool forceRefresh = false)
    {
        if (_isLoading || locations.Count == 0)
            return;

        _searchError = null;
        var locationsToFetch = new List<string>();
        var fetchLondon = false;
        var showLondonNotice = false;
        foreach (var location in locations)
        {
            var isLondon = IsLondon(location);

            if (isLondon && _londonLoad is not null)
                continue;

            _failedLocations.Remove(location);
            var cached = ResultsCache.Get(location);

            if (cached is { } entry)
                StoreLocationResults(location, entry.Listings, entry.LondonAreaNames);

            if (!forceRefresh && cached is { IsFresh: true })
                continue;

            if (isLondon)
            {
                fetchLondon = true;
                showLondonNotice = forceRefresh || cached is null;
            }
            else
                locationsToFetch.Add(location);
        }

        UpdateResults();
        var londonTask = fetchLondon ? LoadLondonAsync(forceRefresh, showLondonNotice) : Task.CompletedTask;

        if (locationsToFetch.Count == 0)
        {
            await londonTask;
            return;
        }

        _isLoading = true;
        var cancellationToken = _pageLifetime.Token;

        try
        {
            foreach (var location in locationsToFetch)
            {
                var outcome = await ResultsCache.RefreshAsync(location, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                if (outcome.Listings is { } listings)
                    StoreLocationResults(location, listings, outcome.LondonAreaNames);
                else
                    _failedLocations.Add(location);

                UpdateResults();
                StateHasChanged();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Leaving the page stops waiting for the shared refresh.
        }
        catch (Exception error)
        {
            Logger.LogError(error, "Couldn’t complete the solicitor search.");
            _searchError = "Couldn’t complete the search. Please try again.";
        }
        finally
        {
            _isLoading = false;

            if (!cancellationToken.IsCancellationRequested)
                StateHasChanged();
        }

        await londonTask;
    }

    private async Task LoadLondonAsync(bool forceRefresh, bool showCompletion)
    {
        using var load = CancellationTokenSource.CreateLinkedTokenSource(_pageLifetime.Token);
        _londonLoad = load;
        _londonProgress = null;
        _failedLondonAreas = 0;
        _showLondonCompletion = false;

        try
        {
            await foreach (var progress in ResultsCache.RefreshLondonAsync(forceRefresh, load.Token))
            {
                load.Token.ThrowIfCancellationRequested();
                _londonProgress = progress;
                _londonAreaNames.UnionWith(progress.AreaNames);

                if (progress.Listings is { } listings)
                    _resultsByLocation[LondonLocation] = listings;

                UpdateResults();
                StateHasChanged();
            }

            if (_londonProgress?.Listings is null)
                _failedLocations.Add(LondonLocation);

            _failedLondonAreas = _londonProgress?.FailedAreas ?? 0;
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested)
        {
            // Deselecting London or leaving the page detaches this view from the shared refresh.
        }
        catch (Exception error)
        {
            Logger.LogError(error, "Couldn’t complete the London search.");
            _failedLocations.Add(LondonLocation);
        }
        finally
        {
            if (ReferenceEquals(_londonLoad, load))
            {
                _londonLoad = null;
                _londonProgress = null;

                if (!load.IsCancellationRequested)
                {
                    _showLondonCompletion = showCompletion;
                    StateHasChanged();
                }
            }
        }
    }

    private static bool IsLondon(string location)
    {
        return location.Equals(LondonLocation, StringComparison.OrdinalIgnoreCase);
    }

    private void StoreLocationResults(string location, IReadOnlyList<SolicitorSearchResult> listings, IReadOnlyList<string> londonAreaNames)
    {
        _resultsByLocation[location] = listings;

        // Keep the baseline choices and add area names returned by a refresh or restored from cache.
        _londonAreaNames.UnionWith(londonAreaNames);
    }

    private IEnumerable<SolicitorSearchResult> GetLocationListings(string location)
    {
        var listings = _resultsByLocation.GetValueOrDefault(location) ?? [];

        if (_londonArea.Length == 0 || !location.Equals(LondonLocation, StringComparison.OrdinalIgnoreCase))
            return listings;

        return listings.Where(listing => listing.LondonAreas.Contains(_londonArea, StringComparer.OrdinalIgnoreCase));
    }

    private string GetLocationChipLabel(string location)
    {
        if (_londonArea.Length > 0 && location.Equals(LondonLocation, StringComparison.OrdinalIgnoreCase))
            return $"{LondonLocation} {_londonArea}";

        return location;
    }

    private void UpdateResults()
    {
        _results = _locations.Where(_selectedLocations.Contains)
            .SelectMany(GetLocationListings)
            .DistinctBy(result => (result.FirmName, result.Location, result.Address,
                result.Postcode, result.PhoneNumber, result.ProfileUri))
            .OrderBy(result => string.IsNullOrWhiteSpace(result.Location))
            .ThenBy(result => result.Location, StringComparer.OrdinalIgnoreCase)
            .ThenBy(result => result.FirmName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        FilterLoadedResults();
    }

    private void ApplyFilter()
    {
        if (_isLoading)
            return;

        _appliedFirmName = _firmName.Trim();
        FilterLoadedResults();
    }

    private void ClearFilter()
    {
        _firmName = string.Empty;
        _appliedFirmName = string.Empty;
        _londonArea = string.Empty;
        UpdateResults();
    }

    private void FilterLoadedResults()
    {
        _visibleResults = _appliedFirmName.Length == 0
            ? _results
            : _results.Where(result => result.FirmName.Contains(_appliedFirmName, StringComparison.OrdinalIgnoreCase)).ToArray();
    }
}
