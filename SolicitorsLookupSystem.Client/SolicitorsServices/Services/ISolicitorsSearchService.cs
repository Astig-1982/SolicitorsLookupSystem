using SolicitorsLookupSystem.Client.SolicitorsServices.Models;

namespace SolicitorsLookupSystem.Client.SolicitorsServices.Services;

/// <summary>
/// Starts a conveyancing search on Solicitors.com.
/// </summary>
public interface ISolicitorsSearchService
{
    /// <summary>
    /// Fetches and parses conveyancing listings for the given location, following the London area's links when needed.
    /// </summary>
    /// <param name="location">The town, city, or county to search for.</param>
    /// <param name="cancellationToken">Cancels the search request.</param>
    /// <returns>The firm listings in source order.</returns>
    Task<IReadOnlyList<SolicitorSearchResult>> SearchAsync(string location, CancellationToken cancellationToken = default);

    /// <summary>
    /// Searches one or more locations and reports the outcome of each search.
    /// </summary>
    /// <param name="locations">The towns, cities, or counties to search. Repeated locations are searched once.</param>
    /// <param name="cancellationToken">Cancels the batch and the current request.</param>
    /// <returns>The outcomes in location order, including failures and confirmed empty results.</returns>
    Task<IReadOnlyList<LocationSearchOutcome>> SearchAsync(IReadOnlyList<string> locations, CancellationToken cancellationToken = default);

    /// <summary>
    /// Streams London listings as area batches are checked.
    /// </summary>
    /// <param name="forceRefresh">Whether to fetch fresh copies of areas already in the cache.</param>
    /// <param name="cancellationToken">Cancels the directory search and outstanding area requests.</param>
    IAsyncEnumerable<LondonSearchProgress> SearchLondonAsync(bool forceRefresh, CancellationToken cancellationToken = default);
}
