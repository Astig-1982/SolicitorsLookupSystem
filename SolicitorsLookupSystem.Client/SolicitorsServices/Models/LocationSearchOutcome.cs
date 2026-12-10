namespace SolicitorsLookupSystem.Client.SolicitorsServices.Models;

/// <summary>
/// The result of searching one location in a batch.
/// </summary>
public sealed class LocationSearchOutcome(string location, IReadOnlyList<SolicitorSearchResult>? listings)
{
    public string Location { get; } = location;

    /// <summary>
    /// The listings retrieved. An empty list means the location has no listings. Null means the search failed.
    /// </summary>
    public IReadOnlyList<SolicitorSearchResult>? Listings { get; } = listings;

    /// <summary>
    /// The area names discovered in the London directory for this search.
    /// </summary>
    public IReadOnlyList<string> LondonAreaNames { get; init; } = [];

    public bool Succeeded => Listings is not null;
}
